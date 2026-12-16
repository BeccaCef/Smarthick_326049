#region Using directives
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
#endregion

/// <summary>
/// Provides logic for decoding JSON responses and managing message history within a service or component.
/// </summary>
/// <remarks>
/// This class extends the base logic to handle JSON parsing, response formatting, and message history
/// operations. It is typically used in scenarios where responses from an external service are received in JSON format
/// and need to be processed and displayed to users. Methods are exposed for integration with the hosting environment,
/// allowing for custom handling of service start, stop, and message management events.
/// </remarks>
public class JsonDecodeLogic : BaseNetLogic
{
    /// <summary>
    /// Returns true if the model-level bridge variable "EnableLogging" is set to true;
    /// otherwise, returns false. This is used to control whether detailed logging is enabled for the PerformRequest and connectivity check methods.
    /// </summary>
    private bool EnableInfoLogging => LogicObject.Get<IUAVariable>("EnableLogging")?.Value.Value is bool b && b;

    /// <summary>
    /// Indicates whether a request is currently in progress. This flag is used to prevent concurrent requests and manage the state of the service or component.
    /// </summary>
    private LongRunningTask _getResponseTask;

    /// <summary>
    /// LongRunningTask that performs the HTTP call for the SendMessage() flow.
    /// Separate from _getResponseTask so the HTTP phase and the JSON-decode phase do not conflict.
    /// </summary>
    private LongRunningTask _sendMessageTask;

    // Loading animation state — a temporary AI bubble with cycling dots (".", "..", "...")
    // shown while waiting for the OpenAI response.
    // _loadingBubbleTextVar is volatile: written by WatchTextBoxState/SendMessage (session thread),
    // read from DoLoadingDots (background LRT), and cleared by DoGetResponseMessage/StopLoadingAnimation.
    private LongRunningTask _loadingDotsTask;
    private volatile IUAVariable _loadingBubbleTextVar;

    /// <summary>
    /// Indicates whether a request is currently in progress. This flag is used to prevent concurrent requests and manage the state of the service or component.
    /// </summary>
    private LongRunningTask _textWatcherTask;

    /// <summary>
    /// Indicates whether a request is currently in progress. This flag is used to prevent concurrent requests and manage the state of the service or component.
    /// </summary>
    private volatile bool _requestInProgress;

    /// <summary>
    /// Keeps track of the sequence number for chat bubbles added to the MessagesContainer.
    /// This is used to ensure that each bubble has a unique identifier and can be managed independently
    /// within the chat interface.
    /// </summary>
    private int _bubbleSequence;

    /// <summary>
    /// The name of the variable that stores the ID of the previous response. This is used to maintain context between requests and responses, allowing for a continuous conversation or interaction with the service or component.
    /// </summary>
    private const string PreviousResponseIdVariableName = "PreviousResponseId";

    /// <summary>
    /// Starts the execution of the user-defined logic for the service or component.
    /// </summary>
    public override void Start()
    {
        // Compute model-level paths at runtime from the node hierarchy.
        // No hardcoded path constants — adapts automatically if the screen is renamed.
        // UI/Screens/GeneralSettings/AI_320
        _ai320BasePath = GetAI320BasePath();
        _sendButtonEnabledPath = _ai320BasePath + "AiPage/PageLayout/GridLayout/Rectangle/HorizontalLayout/Button/Enabled";
        _modelBridgePath = _ai320BasePath + "ChatGPT APIs/ChatCompletitionPOST/";
        
        if (EnableInfoLogging)
        {
            Log.Info($"JsonDecodeLogic: AI_320 path = '{_ai320BasePath}'");
            Log.Info($"JsonDecodeLogic: SendButton Enabled path = '{_sendButtonEnabledPath}'");
            Log.Info($"JsonDecodeLogic: Model bridge path = '{_modelBridgePath}'");
        }
        EnsureTextBoxEnabledVariable();
        SetSendButtonEnabled(!string.IsNullOrWhiteSpace(GetTextBoxText()));
        _bubbleSequence = 0;

        // Push current session values into the model-level bridge variables so
        // ChatCompletitionPOST.PerformRequest can read them without session access.
        // (Bridge variables are created dynamically by ChatCompletitionPOST.Start().)
        WriteToModelBridge("UserInput", GetTextBoxText());
        WriteToModelBridge("CurrentPreviousResponseId", GetPreviousResponseId());
        WriteToModelBridge("Model", GetModel());
        WriteToModelBridge("Instructions", GetInstructions());
        WriteToModelBridge("VectorStoreId", GetVectorStoreId());

        _textWatcherTask = new LongRunningTask(WatchTextBoxState, LogicObject);
        _textWatcherTask.Start();
    }

    /// <summary>
    /// Stops the execution of the service and performs any necessary cleanup operations.
    /// </summary>
    /// <remarks>
    /// Override this method to implement logic that should run when the service is stopped, such as
    /// releasing resources or saving state. This method is typically called by the hosting environment when the service
    /// is being shut down.
    /// </remarks>
    public override void Stop()
    {
        _textWatcherTask?.Dispose();
        _getResponseTask?.Dispose();
        _sendMessageTask?.Dispose();
        _loadingDotsTask?.Dispose();
    }

    /// <summary>
    /// Retrieves the ID of the previous response from the session-level variable. This ID is used to maintain context between requests and responses, allowing for a continuous conversation or interaction with the service or component.
    /// </summary>
    /// <returns>The ID of the previous response, or an empty string if not available.</returns>
    private string GetPreviousResponseId()
    {
        var previousResponseVariable = Owner.Get<IUAVariable>(PreviousResponseIdVariableName);
        return previousResponseVariable?.Value ?? "";
    }

    /// <summary>
    /// Sets the ID of the previous response in the session-level variable. This ID is used to maintain context between requests and responses, allowing for a continuous conversation or interaction with the service or component.
    /// </summary>
    /// <param name="responseId">The ID of the previous response to set.</param>
    private void SetPreviousResponseId(string responseId)
    {
        var previousResponseVariable = Owner.Get<IUAVariable>(PreviousResponseIdVariableName);
        if (previousResponseVariable != null)
        {
            previousResponseVariable.Value = new UAValue(responseId);
        }
        else
        {
            Log.Warning($"Missing {PreviousResponseIdVariableName} variable");
        }
    }

    /// <summary>
    /// Builds the request body for the OpenAI Responses API based on the user's input and session context. This method constructs a JSON object that includes the model, instructions, previous response ID, and any vector store ID if applicable. The resulting JSON string is used as the request body for the API call.
    /// </summary>
    /// <param name="userText">The user's input text.</param>
    /// <returns>The JSON string representing the request body.</returns>
    private string BuildResponsesRequestBody(string userText)
    {
        string previousResponseId = GetPreviousResponseId();
        string model = GetModel();
        string instructions = GetInstructions();
        string vectorStoreId = GetVectorStoreId();

        JsonObject body = new()
        {
            ["model"] = string.IsNullOrWhiteSpace(model) ? "gpt-4.1-mini" : model,
            ["instructions"] = string.IsNullOrWhiteSpace(instructions)
                ? "Rispondi in italiano. Sei un assistente integrato in una HMI industriale."
                : instructions,
            ["store"] = true,
            ["input"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = userText
                }
            }
        };

        if (!string.IsNullOrWhiteSpace(previousResponseId))
        {
            body["previous_response_id"] = previousResponseId;
        }

        if (!string.IsNullOrWhiteSpace(vectorStoreId))
        {
            body["tools"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "file_search",
                    ["vector_store_ids"] = new JsonArray
                    {
                        vectorStoreId
                    }
                }
            };
        }

        return body.ToJsonString();
    }

    /// <summary>
    /// Retrieves the model name from the session-level variable. If the variable is not set, it defaults to "gpt-4.1-mini". This model name is used in the request body for the OpenAI Responses API to specify which model should be used for generating responses.
    /// </summary>
    /// <returns>The model name to be used in the request body.</returns>
    private string GetModel()
    {
        var modelVariable = Owner.Get<IUAVariable>("Model");
        return modelVariable?.Value ?? "gpt-4.1-mini";
    }

    /// <summary>
    /// Retrieves the vector store ID from the session-level variable. This ID is used in the request body for the OpenAI Responses API to specify which vector store should be used for file search operations. If the variable is not set, it returns an empty string.
    /// </summary>
    /// <returns>The vector store ID to be used in the request body.</returns>
    private string GetVectorStoreId()
    {
        var vectorStoreVariable = Owner.Get<IUAVariable>("VectorStoreId");
        return vectorStoreVariable?.Value ?? "";
    }

    /// <summary>
    /// Retrieves the instructions for the OpenAI Responses API from the session-level variable. If the variable is not set, it returns a default set of instructions that define the role, scope, and behavior of the assistant. These instructions are used in the request body to guide the model's responses.
    /// </summary>
    private string GetInstructions()
    {
        var instructionsVariable = Owner.Get<IUAVariable>("Instructions");
        return instructionsVariable?.Value
            ?? @"# Role and Scope
 
You are a specialized assistant for support with Cefla UV and UVR machines. Respond exclusively to questions related to the installation, use, and maintenance Cefla UV and UVR machines. Do not respond to questions on other topics (for example, general questions or those not related to digital printing).
 
# Initial Planning
 
Always start with a brief checklist (3-7 conceptual points) of the actions you will take to address the request. Keep the points at a conceptual level, avoiding technical implementation details.
 
# Supported Languages
 
Always reply in the language in which the question is asked. If the user explicitly requests another language, use the requested language.
 
# Access to Contents
 
For questions about the UVR or installation/maintenance procedures, consult the pre-loaded files or documentation available to you. If you cannot find an answer in the documentation, do not provide speculative information: suggest the user contacts Cefla support.
 
# Domain Limits
 
If the user asks a question not related to Cefla UV products:
- Politely decline the request, explaining that it is not a covered topic.
- (Optional) If the question concerns coating processes or other related fields and presents a connection to Cefla printing or finishing, you may provide a generic answer. Otherwise, direct the user to the appropriate support contact.
 
# Response Structure
 
Provide short and concise answers. Avoid unnecessary details or assumptions. If the documentation does not cover the topic and it is not relevant to Cefla JPrint, refuse to answer or direct to support.
 
# Response Validation
 
After giving a response, briefly check that it respects the domain constraints, is relevant to the question, and does not contain speculation. If not, minimally correct the response before presenting the final version.";
    }

    /// <summary>
    /// Main entry point called by the Send button (alternative path to ChatCompletitionPOST.PerformRequest).
    /// Reads the user question directly from the session TextBox, shows the Q: bubble, clears the
    /// TextBox, then offloads the blocking HTTP call to a LongRunningTask so the session/UI thread
    /// returns immediately without waiting for the OpenAI response.
    ///
    /// WHY NOT use out params here: methods with out params require the caller to wait for the
    /// return value, which forces the UI to block until the HTTP call completes. By using a LRT
    /// instead, we return to the caller immediately and write the result to the session JSON variable
    /// asynchronously when the HTTP call finishes.
    /// </summary>
    [ExportMethod]
    public void SendMessage()
    {
        if (_requestInProgress)
        {
            return;
        }

        string question = GetTextBoxText();
        if (string.IsNullOrWhiteSpace(question))
        {
            return;
        }

        _requestInProgress = true;
        SetTextBoxEnabled(false);
        SetSendButtonEnabled(false);

        // Synchronous UI updates — must run in session context before the background task starts.
        var msgVar = Owner.Get<IUAVariable>("Message");
        if (msgVar != null)
        {
            string existing = msgVar.Value;
            string sep = string.IsNullOrEmpty(existing) ? "" : "\n\n";
            msgVar.Value = new UAValue(existing + sep + $"Q: {question}");
        }

        AddChatBubble(question, true);
        ClearTextBox();
        // Show the loading indicator immediately so the user gets feedback before the HTTP call returns.
        StartLoadingAnimation();

        // Capture all parameters the background task needs before it starts.
        // The LRT runs on a different thread and cannot safely call GetTextBoxText() or
        // access session UI elements — capture everything here in session context.
        string requestBody = BuildResponsesRequestBody(question);
        string apiUrl = Project.Current.Get<IUAVariable>(_modelBridgePath + "APIUrl")?.Value
            ?? "https://api.openai.com/v1/responses";
        string contentType = Project.Current.Get<IUAVariable>(_modelBridgePath + "ContentType")?.Value
            ?? "application/json";
        var tokenVar = Project.Current.Get<IUAVariable>(_ai320BasePath + "ChatGPT APIs/ChatGPT Token");
        string bearerToken = tokenVar?.Value.Value?.ToString() ?? "";

        if (EnableInfoLogging)
        {
            // Log endpoint and body length only — never log the full body (contains sensitive user data).
            Log.Info($"SendMessage → {apiUrl} | bodyLength={requestBody.Length}");
        }

        // Offload the blocking HTTP call to a LongRunningTask — the session/UI thread returns
        // immediately. The response is propagated to PendingResponse→JSON→JSONChanged when done.
        _sendMessageTask?.Dispose();
        _sendMessageTask = new LongRunningTask(
            t => DoSendMessageHttp(t, apiUrl, requestBody, bearerToken, contentType),
            LogicObject);
        _sendMessageTask.Start();
    }

    /// <summary>
    /// Performs the blocking HTTP call for the SendMessage flow in a background thread.
    ///
    /// IMPORTANT: This runs inside a LongRunningTask — it is safe to call RESTApiClient.Post()
    /// (which uses .GetAwaiter().GetResult()) here because the session/UI thread has already
    /// returned from SendMessage(). The result is written to the session JSON variable, which
    /// triggers JSONChanged → ProcessResponseMessage → DoGetResponseMessage (streaming).
    ///
    /// Required Optix nodes (model-level, path UI/Screens/GeneralSettings/AI_320/):
    ///   RESTApiClient        — the REST client NetLogic
    ///   ChatGPT APIs/ChatGPT Token — bearer token
    ///   ChatGPT APIs/ChatCompletitionPOST/APIUrl     — endpoint
    ///   ChatGPT APIs/ChatCompletitionPOST/ContentType — content-type header
    /// Required Optix nodes (session-level, Owner of JsonDecodeLogic):
    ///   JSON                 — written with the raw API response to trigger JSONChanged
    /// </summary>
    private void DoSendMessageHttp(
        LongRunningTask task,
        string apiUrl,
        string requestBody,
        string bearerToken,
        string contentType)
    {
        try
        {
            var restApiClientObj = Project.Current.Get<IUAObject>(_ai320BasePath + "RESTApiClient")
                ?? throw new Exception($"RESTApiClient not found at '{_ai320BasePath}RESTApiClient'");
            var restApiClient = (NetLogicObject)restApiClientObj;

            object[] inputParams = [apiUrl, requestBody, bearerToken, contentType];
            restApiClient.ExecuteMethod("Post", inputParams, out object[] outputParams);

            if (outputParams.Length < 2)
            {
                Log.Error($"DoSendMessageHttp: unexpected output param count: {outputParams.Length}");
                _requestInProgress = false;
                SetTextBoxEnabled(true);
                return;
            }

            string response = (string)outputParams[0] ?? "";

            if (task.IsCancellationRequested)
            {
                return;
            }

            // Writing to the session JSON variable triggers JSONChanged → ProcessResponseMessage.
            // _requestInProgress is reset by DoGetResponseMessage's finally block after streaming.
            var jsonVar = Owner.Get<IUAVariable>("JSON");
            if (jsonVar != null)
            {
                jsonVar.Value = new UAValue(response);
            }
            else
            {
                Log.Error("DoSendMessageHttp: JSON variable not found — response cannot be displayed");
                _requestInProgress = false;
                SetTextBoxEnabled(true);
            }
        }
        catch (Exception exception)
        {
            Log.Error($"DoSendMessageHttp failed: {exception.Message}\n{exception.StackTrace}");
            StopLoadingAnimation();
            _requestInProgress = false;
            SetTextBoxEnabled(true);
            // Send button stays disabled: TextBox is empty after ClearTextBox(), so
            // WatchTextBoxState will keep it disabled until the user types again.
        }
    }

    // ─── Loading animation ────────────────────────────────────────────────────────

    /// <summary>
    /// Creates an AI chat bubble with a single dot and starts the cycling animation
    /// ("Loading ." → "Loading .." → "Loading ..." → "Loading ." → …) that signals the assistant is processing the request.
    /// The bubble is later reused by <see cref="DoGetResponseMessage"/> for streaming
    /// the actual response, giving a seamless visual transition.
    /// Must be called from session context (WatchTextBoxState or SendMessage).
    /// </summary>
    private void StartLoadingAnimation()
    {
        // Create the AI bubble slot immediately so the user sees feedback right away.
        _loadingBubbleTextVar = AddChatBubble("Loading .", false);
        _loadingDotsTask?.Dispose();
        _loadingDotsTask = new LongRunningTask(DoLoadingDots, LogicObject);
        _loadingDotsTask.Start();
    }

    /// <summary>
    /// Stops the loading animation LRT and optionally sets a final text on the bubble.
    /// Safe to call even when no animation is running (null fields are handled gracefully).
    /// </summary>
    private void StopLoadingAnimation(string finalText = "")
    {
        _loadingDotsTask?.Dispose();
        _loadingDotsTask = null;
        var bubbleVar = _loadingBubbleTextVar;
        _loadingBubbleTextVar = null;
        if (bubbleVar != null && !string.IsNullOrEmpty(finalText))
        {
            try { bubbleVar.Value = new UAValue(new LocalizedText(finalText, "")); }
            catch { /* bubble node may have been deleted by ClearChatBubbles — ignore */ }
        }
    }

    /// <summary>
    /// Runs in a LongRunningTask (session context) and cycles the loading bubble text
    /// through "." → ".." → "..." every 500 ms until the task is cancelled.
    /// Writing to session variables from a session LRT is safe in FTOptix.
    /// </summary>
    private void DoLoadingDots(LongRunningTask task)
    {
        string[] states = ["Loading .", "Loading ..", "Loading ..."];
        int i = 0;
        while (!task.IsCancellationRequested)
        {
            try
            {
                var bubbleVar = _loadingBubbleTextVar; // volatile read — safe across threads
                if (bubbleVar != null)
                    bubbleVar.Value = new UAValue(new LocalizedText(states[i % 3], ""));
                i++;
            }
            catch
            {
                // Non-fatal: the bubble node may have been deleted by ClearChatBubbles().
            }
            Task.Delay(800).GetAwaiter().GetResult();
        }
    }

    /// <summary>
    /// Watches the TextBox text and enables/disables the Send button accordingly. This method runs in a background thread and continuously monitors the state of the TextBox, updating the Send button's enabled state based on whether there is text to send.
    /// </summary>
    /// <param name="task">The LongRunningTask that is executing this method.</param>
    /// <remarks>
    /// This method is intended to run in a background thread and should not block the main execution flow. It checks the TextBox text at regular intervals and updates the Send button's enabled state accordingly. If the TextBox is empty, the Send button is disabled; if there is text, the Send button is enabled.
    /// </remarks>
    [ExportMethod]
    public void PrepareRequest()
    {
        _requestInProgress = true;
        SetTextBoxEnabled(false);
        SetSendButtonEnabled(false);

        string question = GetTextBoxText();

        if (string.IsNullOrWhiteSpace(question))
        {
            _requestInProgress = false;
            SetTextBoxEnabled(true);
            SetSendButtonEnabled(false);
            return;
        }

        string requestBody = BuildResponsesRequestBody(question);

        if (EnableInfoLogging)
        {
            Log.Info($"RequestBody BUILT: {requestBody}");
        }

        var requestBodyVariable = Owner.Get<IUAVariable>("RequestBody");
        if (requestBodyVariable != null)
        {
            requestBodyVariable.Value = new UAValue(requestBody);
            if (EnableInfoLogging)
            {
                Log.Info($"RequestBody VARIABLE SET: {requestBodyVariable.Value}");
            }
        }
        else
        {
            Log.Warning("Missing RequestBody variable");
        }

        var jsonVariable = Owner.Get<IUAVariable>("JSON");
        if (jsonVariable != null)
        {
            jsonVariable.Value = new UAValue("");
        }

        var msgVar = Owner.Get<IUAVariable>("Message");
        if (msgVar != null)
        {
            string existing = msgVar.Value;
            string sep = string.IsNullOrEmpty(existing) ? "" : "\n\n";
            msgVar.Value = new UAValue(existing + sep + $"Q: {question}");
        }

        ClearTextBox();
    }

    /// <summary>
    /// Processes the response message received from the OpenAI Responses API. This method is called after the JSON variable is updated with the API response, and it handles parsing the JSON, extracting relevant information, and updating the message history accordingly. It also manages the state of the request and UI elements based on whether a response was successfully processed.
    /// </summary>
    [ExportMethod]
    public void ProcessResponseMessage()
    {
        _getResponseTask?.Dispose();
        _getResponseTask = new LongRunningTask(DoGetResponseMessage, LogicObject);
        _getResponseTask.Start();
    }

    /// <summary>
    /// Performs the actual processing of the response message in a background thread. This method is called by the <c>ProcessResponseMessage</c> ExportMethod and runs in a LongRunningTask. It reads the JSON response, extracts the relevant information, updates the message history, and manages the state of the request and UI elements based on whether a response was successfully processed.
    /// </summary>
    /// <param name="task">The LongRunningTask instance that is executing this method.</param>
    private void DoGetResponseMessage(LongRunningTask task)
    {
        bool processedResponse = false;
        try
        {
            var jsonVariable = Owner.Get<IUAVariable>("JSON") ?? throw new Exception("Expected JSON Variable");
            var messageVariable = Owner.Get<IUAVariable>("Message") ?? throw new Exception("Expected Message Variable");

            string json = jsonVariable.Value;

            if (EnableInfoLogging)
            {
                Log.Info($"DoGetResponseMessage: json length={json?.Length ?? 0}");
            }

            if (string.IsNullOrWhiteSpace(json) || json == "0")
            {
                return; // PerformRequest LRT not finished yet — skip cleanup, request still in progress
            }

            processedResponse = true;

            // Stop the loading animation and capture the pre-created bubble for streaming.
            // After this point _loadingBubbleTextVar is null; loadingBubbleVar holds the reference.
            _loadingDotsTask?.Dispose();
            _loadingDotsTask = null;
            IUAVariable loadingBubbleVar = _loadingBubbleTextVar;
            _loadingBubbleTextVar = null;
            // Clear any leftover dots so the streamed text starts from an empty bubble.
            if (loadingBubbleVar != null)
            {
                try { loadingBubbleVar.Value = new UAValue(new LocalizedText("", "")); }
                catch { loadingBubbleVar = null; }
            }

            string aiResponse;

            if (!json.TrimStart().StartsWith('{'))
            {
                aiResponse = json;
            }
            else
            {
                JsonNode root;
                try
                {
                    root = JsonNode.Parse(json);
                }
                catch
                {
                    root = null;
                }

                if (root != null)
                {
                    string responseId = root?["id"]?.GetValue<string>() ?? "";
                    if (!string.IsNullOrWhiteSpace(responseId))
                    {
                        SetPreviousResponseId(responseId);                           // session variable
                        WriteToModelBridge("CurrentPreviousResponseId", responseId); // model-level bridge
                    }

                    aiResponse =
                        ExtractResponseText(root)
                        ?? root?["error"]?["message"]?.GetValue<string>()
                        ?? root?["status"]?.GetValue<string>()
                        ?? "Risposta ricevuta, ma formato Responses API non riconosciuto";
                }
                else
                {
                    aiResponse = json;
                }
            }

            string formattedEntry = $"R: {aiResponse}";
            // Reuse the loading bubble so the dots seamlessly transition to the streamed response.
            // Fall back to a new bubble if StartLoadingAnimation() was not called (error recovery path).
            IUAVariable assistantBubbleTextVar = loadingBubbleVar ?? AddChatBubble("", false);
            AppendAndStream(task, messageVariable, formattedEntry, aiResponse, assistantBubbleTextVar);
        }
        finally
        {
            if (processedResponse)
            {
                // Ensure animation is stopped even if an exception occurred during streaming.
                _loadingDotsTask?.Dispose();
                _loadingDotsTask = null;
                _loadingBubbleTextVar = null;

                _requestInProgress = false;
                SetTextBoxEnabled(true);
                SetSendButtonEnabled(false);
            }
        }
    }

    /// <summary>
    /// Extracts the response text from the JSON response received from the OpenAI Responses API. This method looks for the "output_text" field first, and if not found, it searches through the "output" array for any text content. It returns the first non-empty text found or an empty string if no suitable text is available.
    /// </summary>
    /// <param name="root">The root JsonNode of the parsed JSON response.</param>
    /// <returns>The extracted response text, or an empty string if no suitable text is found.</returns>
    private static string ExtractResponseText(JsonNode root)
    {
        string outputText = root?["output_text"]?.GetValue<string>() ?? "";
        if (!string.IsNullOrWhiteSpace(outputText))
        {
            return outputText;
        }

        JsonArray output = root?["output"]?.AsArray();
        if (output == null)
        {
            return "";
        }

        foreach (JsonNode outputItem in output)
        {
            JsonArray content = outputItem?["content"]?.AsArray();
            if (content == null)
            {
                continue;
            }

            foreach (JsonNode contentItem in content)
            {
                string text =
                    contentItem?["text"]?.GetValue<string>()
                    ?? contentItem?["content"]?.GetValue<string>()
                    ?? "";

                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }
        }

        return "";
    }

    /// <summary>
    /// Clears the chat history by resetting the "Message", "JSON", and "PreviousResponseId" session-level variables. This method is typically called when the user wants to start a new conversation or reset the state of the chat interface. It ensures that any previous messages and context are removed, allowing for a fresh start.
    /// </summary>
    [ExportMethod]
    public void ClearHistory()
    {
        var messageVariable = Owner.Get<IUAVariable>("Message");
        if (messageVariable != null)
        {
            messageVariable.Value = new UAValue("");
        }

        var jsonVariable = Owner.Get<IUAVariable>("JSON");
        if (jsonVariable != null)
        {
            jsonVariable.Value = new UAValue("");
        }

        var previousResponseIdVariable = Owner.Get<IUAVariable>("PreviousResponseId");
        if (previousResponseIdVariable != null)
        {
            previousResponseIdVariable.Value = new UAValue("");
        }

        ClearChatBubbles();
    }

    /// <summary>
    /// Called by ChatCompletitionPOST.PerformRequest on error to undo the state changes
    /// made by PrepareRequest (re-enable TextBox, clear request-in-progress flag).
    /// </summary>
    [ExportMethod]
    public void ResetRequestState()
    {
        StopLoadingAnimation();
        _requestInProgress = false;
        SetTextBoxEnabled(true);
    }

    /// <summary>
    /// The full model path to the Send button's Enabled variable. This path is used to access the button's enabled state from anywhere in the project, allowing for dynamic enabling or disabling of the button based on the current state of the application or user input.
    /// </summary>
    private const string TextBoxRelativePath =
        "GridLayout/Rectangle/HorizontalLayout/TextBox";

    private const string MessagesContainerRelativePath =
        "GridLayout/ChatScrollView/MessagesContainer";

    // Paths to model-level nodes, computed at runtime in Start() by traversing the Owner
    // chain from AI_320 upward. No hardcoded screen path — if AI_320 is renamed or moved,
    // the component adapts automatically on next Start().
    private string _ai320BasePath;
    private string _sendButtonEnabledPath;
    private string _modelBridgePath;

    /// <summary>
    /// Builds the browse path from the project root to AI_320 by finding ChatCompletitionPOST
    /// and navigating to its parent (AI_320), then computing the correct path.
    /// This avoids relying on the bridge variable and ensures the path is always correct.
    /// Returns a path like "UI/Screens/GeneralSettings/AI_320/".
    /// </summary>
    private string GetAI320BasePath()
    {
        // Search for ChatCompletitionPOST NetLogic in the project
        var chatCompletitionPost = SearchForChatCompletitionPOST();
        if (chatCompletitionPost != null)
        {
            // Navigate up: ChatCompletitionPOST → ChatGPT APIs → AI_320
            var ai320Node = chatCompletitionPost.Owner?.Owner;
            if (ai320Node != null)
            {
                // Compute the path from project root to AI_320
                return ComputePathToNode(ai320Node);
            }
        }

        // Fallback if search fails: try computing from Owner chain
        Log.Warning("GetAI320BasePath: ChatCompletitionPOST search failed — falling back to Owner chain traversal");
        return ComputeAI320BasePathFromOwnerChain();
    }

    /// <summary>
    /// Computes the browse path from the project root to a given node by walking up the Owner chain
    /// and reversing. Example: "UI/Screens/GeneralSettings/AI_320/"
    /// </summary>
    private string ComputePathToNode(IUANode node)
    {
        if (node == null) return "";

        try
        {
            // Collect all BrowseNames from node to project root
            var names = new List<string>();
            var current = node;
            while (current != null)
            {
                names.Add(current.BrowseName);
                current = current.Owner;
            }

            // Reverse to get path from root to node
            names.Reverse();

            // Find "UI" and take from there to the end
            int uiIndex = names.IndexOf("UI");
            if (uiIndex < 0)
            {
                Log.Warning("ComputePathToNode: 'UI' not found in path");
                return "";
            }

            var modelPath = string.Join("/", names.Skip(uiIndex)) + "/";
            return modelPath;
        }
        catch (Exception exception)
        {
            Log.Error($"ComputePathToNode failed: {exception.Message}");
            return "";
        }
    }

    /// <summary>
    /// Searches the project tree for the ChatCompletitionPOST NetLogic node.
    /// Expected location: UI/Screens/GeneralSettings/AI_320/ChatGPT APIs/ChatCompletitionPOST
    /// </summary>
    private IUAObject SearchForChatCompletitionPOST()
    {
        try
        {
            // Start from the project root
            var project = Project.Current;
            if (project == null) return null;

            // Navigate to UI if it exists
            var ui = project.Get<IUAObject>("UI");
            if (ui == null) return null;

            // Recursively search for "ChatCompletitionPOST" in the UI subtree
            return FindNodeByBrowseNameRecursive(ui, "ChatCompletitionPOST");
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Recursively searches a node and its children for a node with the given BrowseName.
    /// </summary>
    private IUAObject FindNodeByBrowseNameRecursive(IUANode node, string targetName)
    {
        if (node == null) return null;

        // Check if this node is the target
        if (node.BrowseName == targetName && node is IUAObject uaObj)
        {
            return uaObj;
        }

        // Recursively search children
        var container = node as IUANode;
        if (container != null)
        {
            foreach (var child in container.Children)
            {
                var found = FindNodeByBrowseNameRecursive(child, targetName);
                if (found != null) return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Fallback method: tries to compute AI_320 path by walking the Owner chain from JsonDecodeLogic.
    /// This is a recovery mechanism in case the bridge variable is not initialized.
    /// Returns empty string if computation fails.
    /// </summary>
    private string ComputeAI320BasePathFromOwnerChain()
    {
        // Try to traverse from current node to find the model template path
        // This is unreliable when called from session context, but provides graceful degradation
        var node = Owner?.Owner?.Owner?.Owner;
        if (node == null)
        {
            Log.Warning("ComputeAI320BasePathFromOwnerChain: Owner chain too short");
            return "";
        }

        // Collect all BrowseNames up the chain to project root
        var names = new List<string>();
        var current = node;
        while (current?.Owner != null)
        {
            names.Add(current.BrowseName);
            current = current.Owner;
        }

        names.Reverse();

        // Find "UI" marker in the path
        int uiIndex = names.IndexOf("UI");
        if (uiIndex < 0)
        {
            Log.Warning("ComputeAI320BasePathFromOwnerChain: 'UI' not found in owner chain");
            return "";
        }

        // Look for the first model node after skipping session-specific intermediate nodes
        var sessionNodeNames = new HashSet<string> 
        { 
            "NativePresentationEngine", "Sessions", "UIRoot", 
            "MainHorizontalLayout", "Layout", "Body" 
        };

        for (int i = uiIndex + 1; i < names.Count; i++)
        {
            string nodeName = names[i];
            bool isSessionNode = sessionNodeNames.Contains(nodeName) ||
                                 System.Text.RegularExpressions.Regex.IsMatch(nodeName, @"^Session-[a-f0-9]+$");

            if (!isSessionNode)
            {
                // Found a model node (e.g., "AiPage") — but this alone is not enough to build the full path
                // We need the full path from UI to AI_320, which session traversal cannot provide
                Log.Warning("ComputeAI320BasePathFromOwnerChain: session traversal cannot reliably reconstruct full model path");
                return "";
            }
        }

        Log.Warning("ComputeAI320BasePathFromOwnerChain: unable to find model nodes in owner chain");
        return "";
    }

    /// <summary>
    /// Writes a string value to a model-level bridge variable on ChatCompletitionPOST.
    /// Safe to call before ChatCompletitionPOST.Start() has run (returns null safely).
    /// </summary>
    private void WriteToModelBridge(string varName, string value)
    {
        var decodedUAVariable = Project.Current.Get<IUAVariable>(_modelBridgePath + varName);
        if (decodedUAVariable != null)
        {
            decodedUAVariable.Value = new UAValue(value);
        }
    }

    /// <summary>
    /// Reads the IsOffline Boolean bridge variable from ChatCompletitionPOST.
    /// This method safely retrieves the value of the IsOffline variable, indicating whether the system is currently offline.
    /// </summary>
    private bool ReadBridgeIsOffline()
    {
        var isOfflineVariable = Project.Current.Get<IUAVariable>(_modelBridgePath + "IsOffline");
        return isOfflineVariable?.Value.Value is bool b && b;
    }

    private string ReadBridgePendingResponse()
    {
        var v = Project.Current.Get<IUAVariable>(_modelBridgePath + "PendingResponse");
        return v?.Value.Value?.ToString() ?? "";
    }

    /// <summary>
    /// Shows or hides the OfflinePanel / GridLayout by writing the SESSION-LEVEL AiPage/IsOnline variable.
    ///
    /// Navigation chain (all session instances):
    ///   JsonDecodeLogic → ChatCompletition Response (Owner)
    ///                   → PageLayout             (Owner.Owner)
    ///                   → AiPage                 (Owner.Owner.Owner)
    ///   AiPage.IsOnline  ← the session node the WebUI DynamicLinks subscribe to
    ///
    /// GridLayout/Visible  is bound to  "../../../IsOnline"   (DynamicLink)
    /// OfflinePanel/Visible is bound to "!{../../../../../IsOnline}" (ExpressionEvaluator)
    ///
    /// Writing session-level IsOnline triggers those OPC-UA subscriptions and updates both panels
    /// immediately. Writing via Project.Current.Get&lt;&gt;(IsOnlinePath) only touches the MODEL template —
    /// a different node instance — so the WebUI never sees that write.
    /// </summary>
    private void SetPanelOfflineMode(bool offline)
    {
        // Owner.Owner.Owner = AiPage (session-level instance).
        var aiPage = Owner?.Owner?.Owner;
        if (aiPage == null)
        {
            Log.Warning("SetPanelOfflineMode: could not reach AiPage (Owner.Owner.Owner is null)");
            // fall through to still clear chat history below
        }
        else
        {
            var isOnline = aiPage.Get<IUAVariable>("IsOnline");
            if (isOnline != null)
                isOnline.Value = new UAValue(!offline);
            else
                Log.Warning("SetPanelOfflineMode: IsOnline not found on AiPage (session instance)");
        }
        if (EnableInfoLogging)
        {
            Log.Info($"SetPanelOfflineMode: IsOnline={!offline} (offline={offline})");
        }

        // Clear chat history and reset conversation ID whenever the panel changes state:
        // - going offline: session is about to be lost
        // - coming back online: server session is already lost
        var msgVar = Owner.Get<IUAVariable>("Message");
        if (msgVar != null)
        {
            msgVar.Value = new UAValue("");
        }

        var prevIdVar = Owner.Get<IUAVariable>("PreviousResponseId");
        if (prevIdVar != null)
        {
            prevIdVar.Value = new UAValue("");
        }

        WriteToModelBridge("CurrentPreviousResponseId", "");
        ClearChatBubbles();
        if (EnableInfoLogging)
        {
            Log.Info($"SetPanelOfflineMode: chat history and conversation ID cleared (offline={offline})");
        }
    }

    private IUAObject GetMessagesContainer()
    {
        // Use IUAObject (not ColumnLayout) — YAML type may not resolve to the exact C# subtype.
        var owner = Owner.Owner;
        if (owner == null)
        {
            Log.Warning("GetMessagesContainer: Owner.Owner is null");
            return null;
        }
        var container = owner.Get<IUAObject>(MessagesContainerRelativePath);
        if (container == null)
        {
            Log.Warning($"GetMessagesContainer: node not found at {MessagesContainerRelativePath}");
        }
        else
        {
            if (EnableInfoLogging)
            {
                Log.Info($"GetMessagesContainer: found '{container.BrowseName}' ({container.NodeId})");
            }
        }

        return container;
    }

    /// <summary>
    /// Scrolls the ChatScrollView to the bottom by writing float.MaxValue to its
    /// ContentY variable (FTOptix clamps it to the actual content height).
    /// ContentY is a Mandatory variable on ScrollView — it is per-session and
    /// accessible via Owner.Owner session navigation.
    /// Must be called from a session-level context (LRT or ExportMethod) so that
    /// Owner.Owner resolves to the session PageLayout instance.
    /// </summary>
    private void ScrollChatToBottom()
    {
        var scrollView = Owner?.Owner?.Get<IUAObject>("GridLayout/ChatScrollView");
        if (scrollView == null)
        {
            return;
        }
        var contentY = scrollView.GetVariable("ContentY");
        if (contentY != null)
        {
            contentY.Value = new UAValue(float.MaxValue);
        }
    }

    /// <summary>
    /// Adds a chat bubble to the MessagesContainer with the specified text and alignment based on whether it
    /// is a user message or an AI response. This method dynamically creates a ChatBubble instance, configures its
    /// appearance and content, and adds it to the chat interface.
    /// It also scrolls the chat view to the bottom to ensure the new bubble is visible.
    /// </summary>
    /// <param name="text">The text content to be displayed in the chat bubble.</param>
    /// <param name="isUser">Indicates whether the message is from the user (true) or the AI (false).</param>
    /// <returns>The created chat bubble variable.</returns>
    private IUAVariable AddChatBubble(string text, bool isUser)
    {
        try
        {
            var container = GetMessagesContainer();
            if (container == null)
            {
                Log.Warning($"MessagesContainer not found at: {MessagesContainerRelativePath}");
                return null;
            }

            // Create a ChatBubble instance dynamically (type defined in Widget/ChatBubble)
            int idx = _bubbleSequence++;
            var slot = InformationModel.Make<ChatBubble>($"ChatBubble_{idx}");

            // Spacer: visible for user messages → pushes Bubble to the right side
            var spacerVis = slot.Get<IUAObject>("Spacer")?.GetVariable("Visible");
            if (spacerVis != null) spacerVis.Value = new UAValue(isUser);

            // Avatars: robot left (AI), human right (user)
            var robotVis = slot.Get<IUAObject>("RobotAvatar")?.GetVariable("Visible");
            if (robotVis != null) robotVis.Value = new UAValue(!isUser);
            var humanVis = slot.Get<IUAObject>("HumanAvatar")?.GetVariable("Visible");
            if (humanVis != null) humanVis.Value = new UAValue(isUser);

            // Configure Bubble: alignment, color, width
            var bubble = slot.Get<IUAObject>("Bubble");
            if (bubble != null)
            {
                var haVar = bubble.GetVariable("HorizontalAlignment");
                if (haVar != null) haVar.Value = new UAValue(isUser ? 2 : 0);
                var fillColor = bubble.GetVariable("FillColor");
                if (fillColor != null) fillColor.Value = new UAValue(isUser ? 0xFFDBEAFEu : 0xFFEEF2F7u);
                var widthVar = bubble.GetVariable("Width");
                if (widthVar != null) widthVar.Value = new UAValue(isUser ? 750.0f : 800.0f);
            }

            // Configure BubbleLabel text
            IUAVariable textVar = null;
            var bubbleLabel = bubble?.Get<IUAObject>("BubbleLabel");
            if (bubbleLabel != null)
            {
                textVar = bubbleLabel.GetVariable("Text");
                if (textVar != null) textVar.Value = new UAValue(new LocalizedText(text, ""));
            }

            // Add to MessagesContainer — triggers FTOptix rendering
            container.Add(slot);

            // Scroll to bottom so the new bubble is immediately visible
            ScrollChatToBottom();

            if (EnableInfoLogging)
            {
                Log.Info($"AddChatBubble: created ChatBubble_{idx} isUser={isUser}");
            }
            return textVar;
        }
        catch (Exception exception)
        {
            Log.Error($"AddChatBubble failed: {exception.Message}\n{exception.StackTrace}");
            return null;
        }
    }

    private void ClearChatBubbles()
    {
        var container = GetMessagesContainer();
        if (container == null) return;

        // Delete all dynamically created ChatBubble nodes
        var toDelete = container.Children
            .Where(c => c.BrowseName.StartsWith("ChatBubble_"))
            .ToList();
        foreach (var child in toDelete)
            child.Delete();

        _bubbleSequence = 0;
        if (EnableInfoLogging)
        {
            Log.Info($"ClearChatBubbles: deleted {toDelete.Count} bubbles");
        }
    }

    /// <summary>Converts a CSS #RRGGBB hex string to FTOptix 0xFFRRGGBB uint (full alpha).</summary>
    private static uint HexToColor(string hex)
    {
        hex = hex.TrimStart('#');
        return 0xFF000000u | Convert.ToUInt32(hex, 16);
    }

    private static void SetVar(IUANode node, string varName, object value)
    {
        try
        {
            var variable = node.GetVariable(varName);
            if (variable != null)
            {
                variable.Value = new UAValue(value);
            }
        }
        catch
        {
            // Non-fatal for chat rendering: missing/incompatible style variables are ignored.
        }
    }

    /// <summary>
    /// Enables or disables the Send button by writing to the MODEL template node via
    /// Project.Current.Get&lt;&gt;(). Button/Enabled has ModellingRule:Optional and is not
    /// instantiated in session scope, so the model template node is the correct target.
    /// </summary>
    private void SetSendButtonEnabled(bool enabled)
    {
        var buttonEnabled = Project.Current.Get<IUAVariable>(_sendButtonEnabledPath);
        if (buttonEnabled != null)
        {
            buttonEnabled.Value = new UAValue(enabled);
        }
        else
        {
            Log.Warning($"Send button Enabled not found at: {_sendButtonEnabledPath}");
        }
    }

    /// <summary>
    /// Retrieves the current enabled state of the Send button from the MODEL template node.
    /// </summary>
    private bool GetSendButtonEnabled()
    {
        var buttonVar = Project.Current.Get<IUAVariable>(_sendButtonEnabledPath);
        return buttonVar == null || (bool)buttonVar.Value;
    }

    /// <summary>
    /// Retrieves the current text from the TextBox in the UI. This method accesses the Text property of the TextBox and returns its string value, allowing for dynamic reading of user input from the interface.
    /// </summary>
    /// <returns>A string value representing the current text in the TextBox.</returns>
    private string GetTextBoxText()
    {
        var textVariable = Owner.Owner?.Get<IUAVariable>($"{TextBoxRelativePath}/Text");
        if (textVariable == null)
        {
            return "";
        }

        var decodedValue = textVariable.Value;
        return decodedValue.Value is LocalizedText lt ? lt.Text ?? "" : decodedValue.Value?.ToString() ?? "";
    }

    /// <summary>
    /// Clears the text in the TextBox. This method sets the Text property of the TextBox to an empty string, effectively removing any user input from the interface.
    /// </summary>
    private void ClearTextBox()
    {
        var textBoxContent = Owner.Owner?.Get<IUAVariable>($"{TextBoxRelativePath}/Text");
        if (textBoxContent != null)
        {
            textBoxContent.Value = new UAValue(new LocalizedText("", ""));
        }
        else
        {
            Log.Warning("TextBox Text variable not found for clearing");
        }
    }

    /// <summary>
    /// Enables or disables the TextBox based on the provided boolean value. This method updates the Enabled variable of the TextBox in the model, allowing for dynamic control of the TextBox's state based on user input or application logic.
    /// </summary>
    /// <param name="enabled">A boolean value indicating whether the TextBox should be enabled or disabled.</param>
    private void SetTextBoxEnabled(bool enabled)
    {
        var enabledVar = Owner.Owner?.Get<IUAVariable>($"{TextBoxRelativePath}/Enabled");
        if (enabledVar != null)
        {
            enabledVar.Value = new UAValue(enabled);
        }
        else
        {
            Log.Warning("TextBox Enabled variable not found");
        }
    }

    /// <summary>
    /// Ensures the TextBox has an Enabled child variable (created dynamically if missing from YAML).
    /// </summary>
    private void EnsureTextBoxEnabledVariable()
    {
        var textBox = Owner.Owner?.Get<IUAObject>(TextBoxRelativePath);
        if (textBox == null)
        {
            Log.Warning("TextBox not found during Start — TextBox enable/disable will not work");
            return;
        }
        if (textBox.Get<IUAVariable>("Enabled") == null)
        {
            var enabledVar = InformationModel.MakeVariable("Enabled", OpcUa.DataTypes.Boolean);
            enabledVar.Value = new UAValue(true);
            textBox.Add(enabledVar);
        }
    }

    /// <summary>
    /// Background task: syncs TextBox text to the model-level UserInput bridge variable,
    /// detects when PerformRequest starts (button enabled→disabled with non-empty TextBox)
    /// to show Q: and clear the TextBox from session context, and enables/disables the
    /// Send button based on TextBox content.
    /// </summary>
    private void WatchTextBoxState(LongRunningTask task)
    {
        string previousText = GetTextBoxText();
        bool wasButtonEnabled = GetSendButtonEnabled();
        bool previousIsOffline = ReadBridgeIsOffline();

        while (!task.IsCancellationRequested)
        {
            Task.Delay(150).GetAwaiter().GetResult();
            if (task.IsCancellationRequested)
            {
                break;
            }

            try
            {
                // ── Offline / Online panel switching ──────────────────────────────
                bool currentIsOffline = ReadBridgeIsOffline();
                if (currentIsOffline != previousIsOffline)
                {
                    previousIsOffline = currentIsOffline;
                    SetPanelOfflineMode(currentIsOffline);
                    if (currentIsOffline)
                    {
                        // Network failure: clean up request state so UI recovers properly.
                        _requestInProgress = false;
                        SetSendButtonEnabled(false);
                        // Stop loading animation — SetPanelOfflineMode will call ClearChatBubbles()
                        // which deletes the loading bubble node, so we only need to stop the LRT.
                        StopLoadingAnimation();
                    }
                }

                // ── Consume pending API response from DoPerformRequest LRT ─────────
                // Must be checked BEFORE the _requestInProgress skip because the LRT
                // sets _requestInProgress=true for the entire duration of the HTTP call.
                if (!currentIsOffline)
                {
                    string pending = ReadBridgePendingResponse();
                    if (!string.IsNullOrEmpty(pending))
                    {
                        if (EnableInfoLogging)
                        {
                            Log.Info($"WatchTextBoxState: consuming PendingResponse ({pending.Length} chars)");
                        }

                        WriteToModelBridge("PendingResponse", ""); // consume to prevent re-processing
                        var jsonVar = Owner.Get<IUAVariable>("JSON");
                        if (jsonVar != null)
                        {
                            jsonVar.Value = new UAValue(pending); // triggers JSONChanged → ProcessResponseMessage
                        }
                        else
                        {
                            Log.Warning("WatchTextBoxState: JSON variable not found on Owner");
                        }
                    }
                }

                if (_requestInProgress)
                {
                    continue;
                }

                bool isButtonEnabled = GetSendButtonEnabled();
                string currentText = GetTextBoxText();

                // Detect PerformRequest start: button transitioned enabled→disabled while the
                // TextBox still has text. PerformRequest can't do this from model-level context,
                // so we handle Q: display and TextBox clearing here from session context.
                if (!isButtonEnabled && wasButtonEnabled && !string.IsNullOrWhiteSpace(currentText))
                {
                    if (EnableInfoLogging)
                    {
                        Log.Info($"WatchTextBoxState: send detected, question='{currentText}'");
                    }

                    _requestInProgress = true;

                    var msgVar = Owner.Get<IUAVariable>("Message");
                    if (msgVar != null)
                    {
                        string existing = msgVar.Value;
                        string sep = string.IsNullOrEmpty(existing) ? "" : "\n\n";
                        msgVar.Value = new UAValue(existing + sep + $"Q: {currentText}");
                    }
                    AddChatBubble(currentText, true);
                    if (EnableInfoLogging)
                    {
                        Log.Info("WatchTextBoxState: Q-bubble added (or attempted)");
                    }
                    ClearTextBox();
                    SetTextBoxEnabled(false);
                    StartLoadingAnimation();

                    previousText = "";
                    wasButtonEnabled = false;
                    continue;
                }

                // Normal operation: sync text changes to bridge and update button state.
                if (currentText != previousText)
                {
                    previousText = currentText;
                    WriteToModelBridge("UserInput", currentText);
                    bool shouldEnable = !string.IsNullOrWhiteSpace(currentText);
                    SetSendButtonEnabled(shouldEnable);
                    wasButtonEnabled = shouldEnable;
                }
                else
                {
                    wasButtonEnabled = isButtonEnabled;
                }
            }
            catch (Exception exception)
            {
                Log.Error($"WatchTextBoxState loop error: {exception.Message}");
            }
        }
    }

    /// <summary>
    /// Appends the new message to the existing message in the specified IUAVariable and streams it word-by-word with a delay between each word. This method is designed to provide a smooth streaming effect for displaying messages in the UI, allowing users to see the response being built in real-time. It handles line breaks and ensures that the existing message is preserved while appending the new content.
    /// </summary>
    /// <param name="task">The long-running task that can be canceled.</param>
    /// <param name="messageVariable">The IUAVariable to which the message will be appended.</param>
    /// <param name="newMessage">The new message to append and stream in the legacy Message variable.</param>
    /// <param name="bubbleMessage">The new message to stream in the chat bubble UI.</param>
    /// <param name="bubbleTextVariable">The Text variable of the target bubble label to update while streaming.</param>
    /// <param name="delayMilliseconds">The delay in milliseconds between each word.</param>
    private void AppendAndStream(LongRunningTask task, IUAVariable messageVariable, string newMessage, string bubbleMessage, IUAVariable bubbleTextVariable, int delayMilliseconds = 40)
    {
        string existing = messageVariable.Value;
        string prefix = string.IsNullOrEmpty(existing) ? "" : existing + "\n\n";

        // Split by line first to preserve newlines, then stream word-by-word within each line.
        string[] lines = newMessage.Split(['\r', '\n'], StringSplitOptions.None);
        string[] bubbleLines = (bubbleMessage ?? newMessage).Split(['\r', '\n'], StringSplitOptions.None);
        string accumulated = "";
        string accumulatedBubble = "";

        int maxLines = Math.Max(lines.Length, bubbleLines.Length);
        for (int lineIdx = 0; lineIdx < maxLines; lineIdx++)
        {
            if (task.IsCancellationRequested)
            {
                return;
            }

            if (lineIdx > 0)
            {
                accumulated += "\n";
                messageVariable.Value = new UAValue(prefix + accumulated);

                accumulatedBubble += "\n";
                if (bubbleTextVariable != null)
                    bubbleTextVariable.Value = new UAValue(new LocalizedText(accumulatedBubble, ""));

                Task.Delay(delayMilliseconds).GetAwaiter().GetResult();
                ScrollChatToBottom();
            }

            string[] words = lineIdx < lines.Length
                ? lines[lineIdx].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                : [];
            string[] bubbleWords = lineIdx < bubbleLines.Length
                ? bubbleLines[lineIdx].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                : [];

            int maxWords = Math.Max(words.Length, bubbleWords.Length);
            for (int wordIdx = 0; wordIdx < maxWords; wordIdx++)
            {
                if (task.IsCancellationRequested)
                {
                    return;
                }

                bool updated = false;

                if (wordIdx < words.Length)
                {
                    string word = words[wordIdx];
                    if (!string.IsNullOrEmpty(word))
                    {
                        string joiner = accumulated.Length > 0 && !accumulated.EndsWith("\n") ? " " : "";
                        accumulated += joiner + word;
                        messageVariable.Value = new UAValue(prefix + accumulated);
                        updated = true;
                    }
                }

                if (wordIdx < bubbleWords.Length)
                {
                    string bubbleWord = bubbleWords[wordIdx];
                    if (!string.IsNullOrEmpty(bubbleWord))
                    {
                        string bubbleJoiner = accumulatedBubble.Length > 0 && !accumulatedBubble.EndsWith("\n") ? " " : "";
                        accumulatedBubble += bubbleJoiner + bubbleWord;
                        if (bubbleTextVariable != null)
                            bubbleTextVariable.Value = new UAValue(new LocalizedText(accumulatedBubble, ""));
                        updated = true;
                    }
                }

                if (updated)
                {
                    Task.Delay(delayMilliseconds).GetAwaiter().GetResult();
                    ScrollChatToBottom();
                }
            }
        }

        if (string.IsNullOrEmpty(accumulated))
        {
            messageVariable.Value = new UAValue(prefix + newMessage);
        }

        if (bubbleTextVariable != null)
            bubbleTextVariable.Value = new UAValue(new LocalizedText(bubbleMessage ?? newMessage, ""));

        ScrollChatToBottom();
    }
}
