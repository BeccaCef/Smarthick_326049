#region Using directives
using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using UAManagedCore;
using FTOptix.NetLogic;
#endregion

public class RESTApiClient : BaseNetLogic
{
    /// <summary>
    /// Represents the HTTP response with its payload and status code.
    /// This struct is used to encapsulate the response data from HTTP requests made by the RESTApiClient class. It contains the response body as a string and the HTTP status code as an integer.
    /// </summary>
    /// <param name="payload">The response body as a string.</param>
    /// <param name="code">The HTTP status code as an integer.</param>
    readonly struct HTTPResponse(string payload, int code)
    {
        /// <summary>
        /// Gets the response body as a string.
        /// </summary>
        public string Payload { get; init; } = payload;

        /// <summary>
        /// Gets the HTTP status code as an integer.
        /// </summary>
        public int Code { get; init; } = code;
    }

    // Reusing a single HttpClient instance avoids socket exhaustion (creating a new HttpClient per
    // request is a well-known anti-pattern). Per-request timeouts are handled via
    // CancellationTokenSource so concurrent calls can each have their own timeout.
    private static readonly HttpClient _sharedHttpClient = new()
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    /// <summary>
    /// Initializes the RESTApiClient logic. This method is called when the NetLogic is started. It can be used to set up any necessary configurations or initial state for the REST API client.
    /// </summary>
    public override void Start()
    {
    }

    /// <summary>
    /// Stops the RESTApiClient logic. This method is called when the NetLogic is stopped. It can be used to clean up any resources or perform any necessary shutdown procedures for the REST API client.
    /// </summary>
    public override void Stop()
    {
    }

    /// <summary>
    /// Retrieves the timeout value from the NetLogic's Timeout variable. This method reads the Timeout variable, which is expected to be defined under the NetLogic, and returns its value as a long representing the timeout duration in milliseconds. If the Timeout variable is not found, an exception is thrown.
    /// </summary>
    /// <returns>The timeout duration in milliseconds.</returns>
    /// <exception cref="Exception">Thrown if the Timeout variable is not found.</exception>
    private long GetTimeout()
    {
        var timeoutVariable = LogicObject.Get<IUAVariable>("Timeout") ?? throw new Exception($"Missing Timeout variable under the NetLogic {LogicObject.BrowseName}");
        return timeoutVariable.Value;
    }

    /// <summary>
    /// Retrieves the User-Agent string from the NetLogic's UserAgent variable. This method reads the UserAgent variable, which is expected to be defined under the NetLogic, and returns its value as a string. If the UserAgent variable is not found, it defaults to "FTOptix".
    /// </summary>
    /// <returns>The User-Agent string.</returns>
    private string GetUserAgent()
    {
        var userAgentVariable = LogicObject.Get<IUAVariable>("UserAgent");
        return userAgentVariable?.Value ?? "FTOptix";
    }

    /// <summary>
    /// Determines if the provided URI scheme is supported. This method checks if the given scheme is either "http" or "https", which are the supported schemes for making HTTP requests. It returns true if the scheme is supported, and false otherwise.
    /// </summary>
    /// <param name="scheme">The URI scheme to check.</param>
    /// <returns>True if the scheme is supported, false otherwise.</returns>
    private static bool IsSupportedScheme(string scheme)
    {
        return scheme == "http" || scheme == "https";
    }

    /// <summary>
    /// Determines if the provided URI scheme is secure. This method checks if the given scheme is "https", which is considered secure for making HTTP requests. It returns true if the scheme is secure, and false otherwise.
    /// </summary>
    /// <param name="scheme">The URI scheme to check.</param>
    /// <returns>True if the scheme is secure, false otherwise.</returns>
    private static bool IsSecureScheme(string scheme)
    {
        return scheme == "https";
    }

    /// <summary>
    /// Builds an HttpRequestMessage based on the provided parameters. This method constructs an HTTP request message with the specified HTTP method (verb), URL, request body, bearer token for authentication, content type, and user agent. It performs validation on the URI scheme and logs warnings if necessary. The constructed HttpRequestMessage is returned for use in making HTTP requests.
    /// </summary>
    /// <param name="verb">The HTTP method to use for the request.</param>
    /// <param name="url">The URL for the HTTP request.</param>
    /// <param name="requestBody">The request body as a string.</param>
    /// <param name="bearerToken">The bearer token for authentication.</param>
    /// <param name="contentType">The content type of the request.</param>
    /// <param name="userAgent">The user agent string.</param>
    /// <returns>The constructed HttpRequestMessage.</returns>
    /// <exception cref="Exception">Thrown when the URI scheme is not supported.</exception>
    private static HttpRequestMessage BuildMessage(
        HttpMethod verb,
        Uri url,
        string requestBody,
        string bearerToken,
        string contentType,
        string userAgent)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            contentType = "application/json";
        }

        if (!IsSupportedScheme(url.Scheme))
        {
            throw new Exception($"The URI scheme {url.Scheme} is not supported");
        }

        if (!IsSecureScheme(url.Scheme) && !string.IsNullOrWhiteSpace(bearerToken))
        {
            Log.Warning("Possible sending of unencrypted confidential information");
        }

        HttpRequestMessage request = new(verb, url);

        if (!string.IsNullOrWhiteSpace(requestBody))
        {
            request.Content = new StringContent(requestBody, System.Text.Encoding.UTF8, contentType);
        }

        if (!string.IsNullOrWhiteSpace(userAgent))
        {
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue(new ProductHeaderValue(userAgent)));
        }

        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        return request;
    }

    /// <summary>
    /// Performs an HTTP request using the provided HttpRequestMessage and timeout.
    /// </summary>
    /// <param name="request">The HttpRequestMessage to send.</param>
    /// <param name="timeout">The timeout for the request.</param>
    /// <returns>A task representing the asynchronous operation, with an HTTPResponse as the result.</returns>
    private static async Task<HTTPResponse> PerformRequest(HttpRequestMessage request, TimeSpan timeout)
    {
        // Per-request CancellationTokenSource: allows each call to have its own timeout
        // while sharing the single _sharedHttpClient instance (thread-safe for concurrent requests).
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            using HttpResponseMessage httpResponse = await _sharedHttpClient.SendAsync(request, cts.Token);
            string responseBody = await httpResponse.Content.ReadAsStringAsync(cts.Token);
            Log.Info($"HTTP Response: Status={httpResponse.StatusCode}, ResponseLength={responseBody.Length}");
            return new HTTPResponse(responseBody, (int)httpResponse.StatusCode);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            Log.Error($"Request timeout after {timeout.TotalMilliseconds:F0}ms");
            throw;
        }
        catch (HttpRequestException httpRequestException)
        {
            Log.Error($"HTTP request failed: {httpRequestException.Message}");
            throw;
        }
        catch (Exception exception)
        {
            Log.Error($"Unexpected error in PerformRequest: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Sends a POST request to the specified API URL with the given request body, bearer token, and content type. The method logs the request and response details, including the response code and length. If an error occurs during the request, it logs the error and sets the response and code accordingly.
    /// </summary>
    /// <param name="apiUrl">The URL of the API endpoint.</param>
    /// <param name="requestBody">The body of the POST request.</param>
    /// <param name="bearerToken">The bearer token for authentication.</param>
    /// <param name="contentType">The content type of the request.</param>
    /// <param name="response">The response from the API.</param>
    /// <param name="code">The HTTP status code of the response.</param>
    [ExportMethod]
    public void Post(
        string apiUrl,
        string requestBody,
        string bearerToken,
        string contentType,
        out string response,
        out int code)
    {
        response = "";
        code = 0;

        // IMPORTANT: This method blocks the calling thread until the HTTP response is received.
        // Never call it directly from the UI/session thread. In the chat flow, use
        // ChatCompletitionPOST.PerformRequest() which already offloads this to a LongRunningTask.
        try
        {
            // Log endpoint and body length only — never log the full request body
            // because it may contain sensitive user data (conversation content, etc.).
            Log.Info($"POST → {apiUrl} | bodyLength={requestBody?.Length ?? 0}");

            if (string.IsNullOrWhiteSpace(bearerToken))
            {
                Log.Warning("No bearer token provided — request will be unauthenticated");
            }

            TimeSpan timeout = TimeSpan.FromMilliseconds(GetTimeout());
            Uri uri = new UriBuilder(apiUrl).Uri;

            var requestMessage = BuildMessage(
                HttpMethod.Post,
                uri,
                requestBody,
                bearerToken,
                contentType,
                GetUserAgent());

            var httpResponse = PerformRequest(requestMessage, timeout).GetAwaiter().GetResult();

            code = httpResponse.Code;
            response = httpResponse.Payload;

            Log.Info($"POST completed: code={code}, responseLength={response.Length}");
            if (code < 200 || code >= 300)
            {
                // Log code and response length only — the error body may contain sensitive data
                Log.Error($"OpenAI error response: code={code}, responseLength={response.Length}");
            }
        }
        catch (Exception exception)
        {
            Log.Error($"POST request failed: {exception.Message}\n{exception.StackTrace}");
            code = -1;
            response = $"Error: {exception.Message}";
        }
    }


    /// <summary>
    /// Sends a GET request to the specified API URL with the given query string and bearer token. The method logs the request and response details, including the response code. If an error occurs during the request, it logs the error and sets the response and code accordingly.
    /// </summary>
    /// <param name="apiUrl">The URL of the API endpoint.</param>
    /// <param name="queryString">The query string to append to the URL.</param>
    /// <param name="bearerToken">The bearer token for authentication.</param>
    /// <param name="response">The response from the API.</param>
    /// <param name="code">The HTTP status code of the response.</param>
    [ExportMethod]
    public void Get(
        string apiUrl,
        string queryString,
        string bearerToken,
        out string response,
        out int code)
    {
        response = "";
        code = 0;

        try
        {
            Log.Info($"GET Request to: {apiUrl}");

            TimeSpan timeout = TimeSpan.FromMilliseconds(GetTimeout());
            UriBuilder uriBuilder = new(apiUrl)
            {
                Query = queryString
            };

            var requestMessage = BuildMessage(
                HttpMethod.Get,
                uriBuilder.Uri,
                "",
                bearerToken,
                "application/json",
                GetUserAgent());

            var httpResponse = PerformRequest(requestMessage, timeout).GetAwaiter().GetResult();

            response = httpResponse.Payload;
            code = httpResponse.Code;

            Log.Info($"GET Response received: Code={code}");
        }
        catch (Exception exception)
        {
            Log.Error($"GET request failed: {exception.Message}");
            code = -1;
            response = $"Error: {exception.Message}";
        }
    }

    /// <summary>
    /// Sends a PUT request to the specified API URL with the given request body, bearer token, and content type. The method logs the request and response details, including the response code and length. If an error occurs during the request, it logs the error and sets the response and code accordingly.
    /// </summary>
    /// <param name="apiUrl">The URL of the API endpoint.</param>
    /// <param name="requestBody">The body of the PUT request.</param>
    /// <param name="bearerToken">The bearer token for authentication.</param>
    /// <param name="contentType">The content type of the request.</param>
    /// <param name="response">The response from the API.</param>
    /// <param name="code">The HTTP status code of the response.</param>
    [ExportMethod]
    public void Put(
        string apiUrl,
        string requestBody,
        string bearerToken,
        string contentType,
        out string response,
        out int code)
    {
        response = "";
        code = 0;

        try
        {
            Log.Info($"PUT Request to: {apiUrl}");

            TimeSpan timeout = TimeSpan.FromMilliseconds(GetTimeout());
            Uri uri = new UriBuilder(apiUrl).Uri;

            Log.Info($"OpenAI request body PUT: {requestBody}");

            var requestMessage = BuildMessage(
                HttpMethod.Put,
                uri,
                requestBody,
                bearerToken,
                contentType,
                GetUserAgent());

            var httpResponse = PerformRequest(requestMessage, timeout).GetAwaiter().GetResult();

            response = httpResponse.Payload;
            code = httpResponse.Code;

            Log.Info($"PUT Response received: Code={code}, ResponseLength={response.Length}");
        }
        catch (Exception exception)
        {
            Log.Error($"PUT request failed: {exception.Message}");
            code = -1;
            response = $"Error: {exception.Message}";
        }
    }
}
