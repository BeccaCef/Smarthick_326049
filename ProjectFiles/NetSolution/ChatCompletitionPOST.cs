#region Using directives
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using System.Threading;
using System.Threading.Tasks;
#endregion

public class ChatCompletitionPOST : BaseNetLogic
{
    /// <summary>
    /// Returns true if the model-level bridge variable "EnableLogging" is set to true;
    /// otherwise, returns false. This is used to control whether detailed logging is enabled for the PerformRequest and connectivity check methods.
    /// </summary>
    private bool EnableInfoLogging => LogicObject.Get<IUAVariable>("EnableLogging")?.Value.Value is bool b && b;

    /// <summary>
    /// LongRunningTask for the connectivity check. Disposed and recreated on each CheckConnectivity()
    /// </summary>
    private LongRunningTask _connectivityTask;

    /// <summary>
    /// LongRunningTask for the periodic connectivity check. Disposed on Stop() and recreated on Start().
    /// This task runs in the background and checks connectivity every 30 seconds.
    /// </summary>
    private LongRunningTask _periodicConnectivityTask;

    /// <summary>
    /// LongRunningTask for the PerformRequest() method. Disposed and recreated on each PerformRequest() call. This task runs in the background and performs the HTTP request to the OpenAI API.
    /// </summary>
    private LongRunningTask _requestTask;

    // Shared HttpClient for connectivity checks — avoids creating a new socket on every 10-second check.
    // Per-check timeouts are handled via CancellationTokenSource (see PerformConnectivityCheck).
    private static readonly HttpClient _connectivityHttpClient = new();

    /// <summary>
    /// Called when the NetLogic is started. Initializes bridge variables and starts the periodic connectivity check.
    /// The bridge variables are used for communication between the session and the model.
    /// </summary>
    public override void Start()
    {
        // Compute and store the AI_320 base path so session-level JsonDecodeLogic can read it
        string ai320BasePath = ComputeAI320BasePath();

        // Create model-level bridge variables for session→model communication.
        // JsonDecodeLogic.WatchTextBoxState (session LRT) keeps UserInput current.
        // JsonDecodeLogic.DoGetResponseMessage keeps CurrentPreviousResponseId current.
        EnsureVar("AI320BasePath", OpcUa.DataTypes.String, ai320BasePath);
        EnsureVar("UserInput", OpcUa.DataTypes.String, "");
        EnsureVar("CurrentPreviousResponseId", OpcUa.DataTypes.String, "");
        EnsureVar("Model", OpcUa.DataTypes.String, "gpt-4.1-mini");
        EnsureVar("Instructions", OpcUa.DataTypes.String,
            "Rispondi nella lingua con cui ti pongono le domande. Sei un assistente integrato in una macchina Cefla industriale.");
        EnsureVar("VectorStoreId", OpcUa.DataTypes.String, "");
        EnsureVar("IsOffline", OpcUa.DataTypes.Boolean, false);
        EnsureVar("PendingResponse", OpcUa.DataTypes.String, "");

        // Bridge variables for async request state — polled by UI/WatchTextBoxState.
        // IsBusy: true while an HTTP request is in flight (set/cleared by DoPerformRequest).
        // ResponseCode: last HTTP status code (-1 = network/timeout error, 0 = not yet called).
        // LastError: human-readable error description; empty string means no error.
        EnsureVar("IsBusy", OpcUa.DataTypes.Boolean, false);
        EnsureVar("ResponseCode", OpcUa.DataTypes.Int32, 0);
        EnsureVar("LastError", OpcUa.DataTypes.String, "");

        if (EnableInfoLogging)
        {
            Log.Info($"ChatCompletitionPOST: AI_320 base path = '{ai320BasePath}'");
        }

        // Periodic background connectivity check: shows/hides the Offline panel
        // automatically without waiting for the user to press Send.
        _periodicConnectivityTask = new LongRunningTask(RunPeriodicConnectivityCheck, LogicObject);
        _periodicConnectivityTask.Start();
    }

    /// <summary>
    /// Called when the NetLogic is stopped. Disposes of any running LongRunningTasks to clean up resources.
    /// </summary>
    public override void Stop()
    {
        _connectivityTask?.Dispose();
        _periodicConnectivityTask?.Dispose();
        _requestTask?.Dispose();
    }

    // ─── Bridge variable helpers ──────────────────────────────────────────────

    /// <summary>
    /// Computes the browse path from the project root to AI_320 (the parent of this ChatCompletitionPOST NetLogic).
    /// Walks the Owner chain from AI_320 up to the project root, then reverses to get
    /// the path from root down to AI_320. Example: "UI/Screens/GeneralSettings/AI_320/"
    /// </summary>
    private string ComputeAI320BasePath()
    {
        try
        {
            // LogicObject is ChatCompletitionPOST, LogicObject.Owner is AI_320
            var ai320Node = LogicObject.Owner;
            if (ai320Node == null)
            {
                Log.Warning("ComputeAI320BasePath: LogicObject.Owner (AI_320) is null");
                return "";
            }

            // Collect all BrowseNames from AI_320 up to the project root
            var names = new List<string>();
            var current = ai320Node;
            while (current != null)
            {
                names.Add(current.BrowseName);
                current = current.Owner;
            }

            // Reverse to get path from root toward AI_320
            names.Reverse();

            // Find "UI" in the path and take everything from "UI" onward
            int uiIndex = names.IndexOf("UI");
            if (uiIndex < 0)
            {
                Log.Warning("ComputeAI320BasePath: 'UI' not found in path to AI_320");
                return "";
            }

            // Take from "UI" to the end (which should end with "AI_320")
            var modelPath = string.Join("/", names.Skip(uiIndex)) + "/";
            return modelPath;
        }
        catch (Exception exception)
        {
            Log.Error($"ComputeAI320BasePath failed: {exception.Message}");
            return "";
        }
    }

    /// <summary>
    /// Creates a model-level variable on this NetLogic node if it doesn't exist yet.
    /// </summary>
    private void EnsureVar(string name, NodeId dataType, object defaultValue)
    {
        if (LogicObject.Get<IUAVariable>(name) == null)
        {
            var chatCompletionVariable = InformationModel.MakeVariable(name, dataType);
            chatCompletionVariable.Value = new UAValue(defaultValue);
            LogicObject.Add(chatCompletionVariable);
        }
    }

    /// <summary>
    /// Reads a bridge variable by name; returns fallback if missing or null.
    /// </summary>
    private string ReadVar(string name, string fallback = "")
    {
        return LogicObject.Get<IUAVariable>(name)?.Value.Value?.ToString() ?? fallback;
    }

    // ─── Model-level REST infrastructure ─────────────────────────────────────

    /// <summary>
    /// Returns the RESTApiClient NetLogic object from the model-level path. Throws an exception if not found. This is used to call the Post method for the OpenAI API request.
    /// </summary>
    /// <returns>The RESTApiClient NetLogic object.</returns>
    /// <exception cref="Exception">Thrown if the RESTApiClient is not found.</exception>
    private NetLogicObject GetRestApiClient()
    {
        var restApiClient = LogicObject.Owner?.Owner?.Get<IUAObject>("RESTApiClient");
        return restApiClient == null
            ? throw new Exception("Missing RESTApiClient at AI_320/RESTApiClient")
            : (NetLogicObject)restApiClient;
    }

    /// <summary>
    /// Returns the API URL from the model-level bridge variable. Defaults to the OpenAI Responses API if not set. This is used to determine where to send the HTTP request.
    /// </summary>
    /// <returns>The API URL as a string.</returns>
    private string GetApiUrl()
        => LogicObject.Get<IUAVariable>("APIUrl")?.Value ?? "https://api.openai.com/v1/responses";

    /// <summary>
    ///  Returns the Content-Type header value from the model-level bridge variable. Defaults to "application/json" if not set. This is used to set the Content-Type header for the HTTP request.
    /// </summary>
    /// <returns>The Content-Type header value as a string.</returns>
    private string GetContentType()
        => LogicObject.Get<IUAVariable>("ContentType")?.Value ?? "application/json";

    /// <summary>
    /// Returns the Bearer token from the model-level bridge variable. Defaults to an empty string if not set. This is used to set the Authorization header for the HTTP request.
    /// </summary>
    /// <returns>The Bearer token as a string.</returns>
    private string GetBearerToken()
    {
        var chatGptToken = LogicObject.Owner?.Get<IUAVariable>("ChatGPT Token");
        return chatGptToken?.Value.Value?.ToString() ?? "";
    }


    /// <summary>
    /// Updates the model-level IsOnline variable and, critically, the IsOffline bridge variable that
    /// JsonDecodeLogic.WatchTextBoxState polls every 150 ms. When WatchTextBoxState detects the bridge
    /// change it calls SetPanelOfflineMode in the SESSION context, which then writes to the
    /// session-level AiPage/IsOnline node — the one the WebUI DynamicLinks actually subscribe to —
    /// so GridLayout/OfflinePanel visibility updates immediately in the browser.
    ///
    /// Navigation: LogicObject.Owner.Owner = AI_320 (model node);
    /// "AiPage/IsOnline" is relative to AI_320 — no absolute path needed.
    /// </summary>
    /// <param name="offline">True if the system is offline; false if online.</param>
    private void SetIsOffline(bool offline)
    {
        bool online = !offline;

        // Update model-level IsOnline via relative navigation:
        // LogicObject (ChatCompletitionPOST) → Owner (ChatGPT APIs) → Owner.Owner (AI_320) → AiPage/IsOnline
        var isOnlineVar = LogicObject.Owner?.Owner?.Get<IUAVariable>("AiPage/IsOnline");
        if (isOnlineVar != null)
            isOnlineVar.Value = new UAValue(online);
        else
            Log.Error("SetIsOffline: IsOnline not found via LogicObject.Owner.Owner/AiPage/IsOnline");

        // Update the bridge variable polled by JsonDecodeLogic.WatchTextBoxState.
        // A change here causes SetPanelOfflineMode to run in session context and write the
        // session-level IsOnline, which triggers the WebUI DynamicLink subscriptions.
        var isOfflineBridge = LogicObject.GetVariable("IsOffline");
        if (isOfflineBridge != null)
            isOfflineBridge.Value = new UAValue(offline);
        else
            Log.Error("SetIsOffline: IsOffline bridge variable not found on LogicObject");

        Log.Info($"SetIsOffline({offline}): IsOnline={online}");
    }

    // ─── Responses API request body builder ──────────────────────────────────

    /// <summary>
    /// Builds the JSON request body for the OpenAI Responses API based on model-level bridge variables
    /// and the user input. This includes the model, instructions, previous response ID, and optional vector store ID.
    /// </summary>
    /// <param name="userText">The user input text to send to the API.</param>
    /// <returns>The JSON request body as a string.</returns>
    private string BuildResponsesRequestBody(string userText)
    {
        string previousResponseId = ReadVar("CurrentPreviousResponseId");
        string model = ReadVar("Model", "gpt-4.1-mini");
        string instructions = ReadVar("Instructions", "Rispondi nella lingua con cui ti pongono le domande. Sei un assistente integrato in una macchina Cefla industriale.");
        string vectorStoreId = ReadVar("VectorStoreId");

        JsonObject body = new()
        {
            ["model"] = string.IsNullOrWhiteSpace(model) ? "gpt-4.1-mini" : model,
            ["instructions"] = string.IsNullOrWhiteSpace(instructions)
                ? "Rispondi in italiano. Sei un assistente integrato in una HMI industriale."
                : instructions,
            ["store"] = true,
            ["input"] = new JsonArray
            {
                new JsonObject { ["role"] = "user", ["content"] = userText }
            }
        };

        if (!string.IsNullOrWhiteSpace(previousResponseId))
            body["previous_response_id"] = previousResponseId;

        if (!string.IsNullOrWhiteSpace(vectorStoreId))
        {
            body["tools"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "file_search",
                    ["vector_store_ids"] = new JsonArray { vectorStoreId }
                }
            };
        }

        return body.ToJsonString();
    }

    // ─── Button enabled (ModellingRule:Optional — shared between template and session) ──

    /// <summary>
    /// Enables or disables the Send button using relative navigation:
    /// LogicObject (ChatCompletitionPOST) → Owner (ChatGPT APIs) → Owner.Owner (AI_320)
    /// → AiPage/PageLayout/GridLayout/Rectangle/HorizontalLayout/Button/Enabled.
    /// No absolute path constant needed.
    /// </summary>
    /// <param name="enabled">True to enable the Send button, false to disable it.</param>
    private void SetSendButtonEnabled(bool enabled)
    {
        var sendButtonEnabled = LogicObject.Owner?.Owner?.Get<IUAVariable>(
            "AiPage/PageLayout/GridLayout/Rectangle/HorizontalLayout/Button/Enabled");
        if (sendButtonEnabled != null)
        {
            sendButtonEnabled.Value = new UAValue(enabled);
        }
        else
        {
            Log.Warning("Send button Enabled not found via LogicObject.Owner.Owner/AiPage/PageLayout/.../Button/Enabled");
        }
    }

    // ─── ExportMethod ─────────────────────────────────────────────────────────

    /// <summary>
    /// Called by the Send button (YAML-wired). Reads the user question from the
    /// model-level <c>UserInput</c> bridge variable — kept current by
    /// <c>JsonDecodeLogic.WatchTextBoxState</c> — builds the Responses API body,
    /// calls the REST API, and returns the raw JSON via <paramref name="response"/>.
    ///
    /// The YAML DynamicLink propagates the returned value automatically:
    ///   Button/OutputArguments/response → ChatCompletition Response/JSON
    ///   → JSONChanged → session JsonDecodeLogic.ProcessResponseMessage
    ///
    /// Q: display and TextBox clearing are handled by WatchTextBoxState when it
    /// detects the button transitioning from enabled→disabled.
    /// </summary>
    /// <param name="requestBody">The JSON request body to send to the OpenAI Responses API.</param>
    /// <param name="bearerToken">The Bearer token for authorization. If empty, the request will be unauthenticated.</param>
    /// <param name="response">The raw JSON response from the OpenAI API.</param>
    /// <param name="code">The HTTP status code returned by the OpenAI API.</param>
    [ExportMethod]
    public void PerformRequest(string requestBody, string bearerToken, out string response, out int code)
    {
        response = "";
        code = 0;
        SetSendButtonEnabled(false);
        // HTTP call runs in a LRT so the exported method returns immediately (no UI freeze).
        // Result is written to OutputArguments/response (ModellingRule:Optional) by the LRT;
        // the DynamicLink propagates it to JSON → JSONChanged → ProcessResponseMessage.
        _requestTask?.Dispose();
        _requestTask = new LongRunningTask(DoPerformRequest, LogicObject);
        _requestTask.Start();
    }

    /// <summary>
    /// Performs the actual HTTP request to the OpenAI Responses API in a background thread.
    /// This method is called by the <c>PerformRequest</c> ExportMethod and runs in a LongRunningTask. It reads the user input, builds the request body, calls the REST API, and writes the response to the model-level <c>OutputArguments/response</c> variable. It also updates the <c>IsOffline</c> bridge variable based on connectivity.
    /// </summary>
    /// <param name="task">The LongRunningTask that is executing this method.</param>
    private void DoPerformRequest(LongRunningTask task)
    {
        // Signal that an HTTP request is in flight.
        // IsBusy is read by WatchTextBoxState (session LRT) and can be bound to a loading indicator in YAML.
        var busyVar = LogicObject.Get<IUAVariable>("IsBusy");
        if (busyVar != null) busyVar.Value = new UAValue(true);
        var lastErrorVar = LogicObject.Get<IUAVariable>("LastError");
        if (lastErrorVar != null) lastErrorVar.Value = new UAValue("");

        try
        {
            string userText = ReadVar("UserInput");
            if (string.IsNullOrWhiteSpace(userText))
            {
                Log.Warning("DoPerformRequest: UserInput is empty — WatchTextBoxState may not have synced yet");
                SetSendButtonEnabled(true);
                return;
            }

            string generatedBody = BuildResponsesRequestBody(userText);
            if (EnableInfoLogging)
            {
                // Log endpoint and body length only — never log the full body (contains sensitive user messages).
                Log.Info($"DoPerformRequest → {GetApiUrl()} | bodyLength={generatedBody.Length}");
            }

            var startTime = DateTime.UtcNow;
            object[] inputParams = [GetApiUrl(), generatedBody, GetBearerToken(), GetContentType()];
            object[] outputParams = [];
            GetRestApiClient().ExecuteMethod("Post", inputParams, out outputParams);
            var elapsed = DateTime.UtcNow - startTime;

            if (outputParams.Length != 2)
            {
                Log.Warning($"Unexpected REST output param count: {outputParams.Length}");
                var rcBad = LogicObject.Get<IUAVariable>("ResponseCode");
                if (rcBad != null) rcBad.Value = new UAValue(-1);
                var leBad = LogicObject.Get<IUAVariable>("LastError");
                if (leBad != null) leBad.Value = new UAValue("Unexpected output param count from RESTApiClient");
                SetIsOffline(true);
                return;
            }

            string responseStr = (string)outputParams[0] ?? "";
            int codeVal = outputParams[1] is int c ? c : 0;

            // Write HTTP status code to bridge variable for diagnostic / UI display.
            var rcVar = LogicObject.Get<IUAVariable>("ResponseCode");
            if (rcVar != null) rcVar.Value = new UAValue(codeVal);

            if (EnableInfoLogging)
            {
                Log.Info($"DoPerformRequest: HTTP code={codeVal}, responseLength={responseStr.Length}, elapsed={elapsed.TotalMilliseconds:F0}ms");
            }

            if (codeVal < 0)
            {
                // Network/timeout error — code=-1 is set by RESTApiClient.Post() on exception.
                var leVar = LogicObject.Get<IUAVariable>("LastError");
                if (leVar != null)
                    leVar.Value = new UAValue(string.IsNullOrEmpty(responseStr) ? "HTTP request failed" : responseStr);
                responseStr = ""; // prevent raw error string from appearing in chat bubbles
                SetIsOffline(true);
            }
            else if (codeVal >= 400)
            {
                // Server was reachable but returned an HTTP error code.
                string snippet = responseStr.Length > 200 ? responseStr[..200] : responseStr;
                var leVar = LogicObject.Get<IUAVariable>("LastError");
                if (leVar != null) leVar.Value = new UAValue($"HTTP {codeVal}: {snippet}");
                Log.Warning($"DoPerformRequest: server returned HTTP {codeVal}");
                SetIsOffline(false); // reachable — do not go offline for API-level errors
            }
            else
            {
                SetIsOffline(false);
            }

            // Write the response to the PendingResponse bridge variable.
            // WatchTextBoxState (session LRT) polls it every 150ms and, when non-empty, copies
            // the value to the session-level JSON variable → JSONChanged fires → ProcessResponseMessage.
            var pendingVar = LogicObject.Get<IUAVariable>("PendingResponse");
            if (pendingVar != null)
                pendingVar.Value = new UAValue(responseStr);
            else
                Log.Warning("PendingResponse bridge variable not found on LogicObject");
        }
        catch (Exception exception)
        {
            Log.Error($"DoPerformRequest error: {exception.Message}\n{exception.StackTrace}");
            var leEx = LogicObject.Get<IUAVariable>("LastError");
            if (leEx != null) leEx.Value = new UAValue(exception.Message);
            var rcEx = LogicObject.Get<IUAVariable>("ResponseCode");
            if (rcEx != null) rcEx.Value = new UAValue(-1);
            SetIsOffline(true);
        }
        finally
        {
            // Always reset IsBusy, even if an exception occurred or early return was hit.
            var busyFinal = LogicObject.Get<IUAVariable>("IsBusy");
            if (busyFinal != null) busyFinal.Value = new UAValue(false);
        }
    }

    // ─── Connectivity check (called by Refresh button on the Offline panel) ──

    /// <summary>
    /// Starts a background check against the OpenAI endpoint.
    /// Any HTTP response (including 401) means the server is reachable and the
    /// model-level <c>IsOffline</c> bridge variable is cleared to <c>false</c>,
    /// which causes <c>JsonDecodeLogic.WatchTextBoxState</c> to restore the Online panel.
    /// </summary>
    [ExportMethod]
    public void CheckConnectivity()
    {
        _connectivityTask?.Dispose();
        _connectivityTask = new LongRunningTask(DoCheckConnectivity, LogicObject);
        _connectivityTask.Start();
    }

    /// <summary>
    /// Performs the actual connectivity check in a background thread. This method is called by the <c>CheckConnectivity</c> ExportMethod and runs in a LongRunningTask. It attempts to reach the OpenAI endpoint and updates the <c>IsOffline</c> bridge variable based on the result.
    /// </summary>
    /// <param name="task">The LongRunningTask that is executing this method.</param>
    private void DoCheckConnectivity(LongRunningTask task)
        => PerformConnectivityCheck();

    /// <summary>
    /// Runs a periodic connectivity check in a background thread. This method is called by the <c>Start</c> method and runs in a LongRunningTask. It checks connectivity every 30 seconds and updates the <c>IsOffline</c> bridge variable based on the result.
    /// </summary>
    /// <param name="task">The LongRunningTask that is executing this method.</param>
    private void RunPeriodicConnectivityCheck(LongRunningTask task)
    {
        // Brief startup delay so the project finishes initialising before the first check.
        Task.Delay(5000).GetAwaiter().GetResult();
        if (task.IsCancellationRequested) return;

        try { PerformConnectivityCheck(); } catch (Exception ex) { Log.Error($"PeriodicConnectivityCheck error: {ex.Message}"); }

        while (!task.IsCancellationRequested)
        {
            Task.Delay(10000).GetAwaiter().GetResult(); // check every 10 s
            if (task.IsCancellationRequested) break;
            try { PerformConnectivityCheck(); } catch (Exception ex) { Log.Error($"PeriodicConnectivityCheck error: {ex.Message}"); }
        }
    }

    /// <summary>
    /// Performs a connectivity check against the OpenAI endpoint. If the endpoint is reachable, the <c>IsOffline</c> bridge variable is set to <c>false</c>; otherwise, it is set to <c>true</c>. This method is called by both the <c>DoCheckConnectivity</c> and <c>RunPeriodicConnectivityCheck</c> methods.
    /// </summary>
    private void PerformConnectivityCheck()
    {
        try
        {
            if (EnableInfoLogging)
            {
                Log.Info("ConnectivityCheck: testing OpenAI endpoint...");
            }
            // Use CancellationTokenSource for a per-check timeout instead of creating a new
            // HttpClient instance every 10 seconds (avoids socket exhaustion over time).
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            // Any HTTP response (even 401/403) means the server is reachable.
            _connectivityHttpClient.GetAsync("https://api.openai.com/v1/models", cts.Token).GetAwaiter().GetResult();
            if (EnableInfoLogging)
            {
                Log.Info("ConnectivityCheck: reachable → online");
            }
            SetIsOffline(false);
        }
        catch (Exception exception)
        {
            Log.Warning($"ConnectivityCheck: unreachable — {exception.Message}");
            try { SetIsOffline(true); } catch (Exception setEx) { Log.Error($"SetIsOffline error: {setEx.Message}"); }
        }
    }
}
