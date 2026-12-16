#region Using directives
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.UI;
using FTOptix.NativeUI;
using FTOptix.HMIProject;
using FTOptix.Retentivity;
using FTOptix.CoreBase;
using FTOptix.Core;
using FTOptix.NetLogic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using FTOptix.AuditSigning;
using FTOptix.SerialPort;
using FTOptix.ODBCStore;
#endregion

public class WeServerRuntimeNetLogic : BaseNetLogic
{
    private HttpListener listener;
    private Thread serverThread;
    private bool isRunning = true;
    private string webRoot;

    public override void Start()
    {
        string indexFile = new ResourceUri(LogicObject.GetVariable("WebRoot").Value).Uri;

        webRoot = Path.GetDirectoryName(indexFile);
        Log.Info(webRoot);

    }

    [ExportMethod]
    public void StartServer()
    {
       // serverThread = null;
        serverThread = new Thread(RunServer);
        serverThread.IsBackground = true;
        serverThread.Start();
    }

    private void RunServer()
    {
        listener = new HttpListener();
        listener.Prefixes.Add("http://127.0.0.1:3030/");
        listener.Start();

        while (isRunning)
        {
            try
            {
                var context = listener.GetContext();
                HandleRequest(context);
            }
            catch (Exception ex)
            {
                Log.Error("WebServer", "Errore nel server: " + ex.Message);
            }
        }

        listener.Stop();
    }

    private void HandleRequest(HttpListenerContext context)
    {
        string urlPath = context.Request.Url.AbsolutePath.TrimStart('/');
        if (string.IsNullOrEmpty(urlPath))
            urlPath = "index.html";

        string filePath = Path.Combine(webRoot, urlPath);
        if (File.Exists(filePath))
        {
            byte[] fileBytes = File.ReadAllBytes(filePath);
            context.Response.ContentType = GetContentType(filePath);
            context.Response.StatusCode = 200;
            context.Response.OutputStream.Write(fileBytes, 0, fileBytes.Length);
        }
        else
        {
            byte[] errorMessage = Encoding.UTF8.GetBytes("404 - File not found");
            context.Response.StatusCode = 404;
            context.Response.OutputStream.Write(errorMessage, 0, errorMessage.Length);
        }
        context.Response.Close();
    }


    private string GetContentType(string filePath)
    {
        return Path.GetExtension(filePath).ToLower() switch
        {
            ".html" => "text/html",
            ".js" => "application/javascript",
            ".css" => "text/css",
            ".png" => "image/png",
            ".jpg" => "image/jpeg",
            ".gif" => "image/gif",
            ".obj" => "model/obj",
            _ => "application/octet-stream"
        };
    }


    [ExportMethod]
    public string GenerateRandomString()
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        Random random = new Random();
        return new string(Enumerable.Repeat(chars, 10)
            .Select(s => s[random.Next(s.Length)]).ToArray());
    }


    public override void Stop()
    {
        isRunning = false;
        listener.Close();
        serverThread.Join();
    }
}
