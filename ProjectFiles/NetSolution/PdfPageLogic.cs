using System;
using UAManagedCore;
using FTOptix.NetLogic;
using FTOptix.UI;
using FTOptix.Core;
using System.IO; 
using FTOptix.WebUI;

public class PdfPageLogic : BaseNetLogic
{
    public override void Start()
    {
        var browser = Owner as WebBrowser;
        if (browser == null) return;

        try
        {
            // Cerchiamo la variabile direttamente all'interno del NetLogic (LogicObject)
            var paginaAllarmeVar = LogicObject.GetVariable("PaginaAllarme"); 
            string NomePDF = LogicObject.GetVariable("NomePDF").Value;
            int paginaAllarmeValue = 0; // Valore di default in caso di errore

            if (paginaAllarmeVar != null)
            {
                // Cast diretto a int, dato che la variabile è già un Int32
                paginaAllarmeValue = (int)paginaAllarmeVar.Value;
            }
            else
            {
                Log.Warning("PDF_Logic", "Variabile 'PaginaAllarme' non trovata nel NetLogic. Verrà usato 0.");
            }

            // Sommiamo 1 al valore letto
            int targetPage = paginaAllarmeValue + 1;

            //string pdfTarget = "/storage/sd1/Documentation/Alarms/ManualeAllarmiUV.pdf";
            string pdfTarget = $"/storage/sd1/Documentation/Alarms/{NomePDF}.pdf";
            string templateName = "/storage/sd1/Documentation/Alarms/pdf_template.html";
            string outputName = "pdf_loaded.html"; 

            var projectUri = ResourceUri.FromProjectRelativePath("");
            string projectFolder = projectUri.Uri.Replace("file://", "");
            if (projectFolder.StartsWith("file:/")) projectFolder = projectFolder.Substring(6);

            string templatePath = Path.Combine(projectFolder, templateName);
            string outputPath = Path.Combine(projectFolder, outputName);

            if (File.Exists(templatePath))
            {
                string htmlContent = File.ReadAllText(templatePath);
                htmlContent = htmlContent.Replace("##FILE##", pdfTarget);
                htmlContent = htmlContent.Replace("##PAGE##", targetPage.ToString());

                File.WriteAllText(outputPath, htmlContent);

                string finalUrl = "file://" + outputPath;
                browser.URL = string.Empty;
                browser.URL = finalUrl;

                Log.Info("PDF_Logic", "PDF caricato con restrizioni stampa attive a pagina " + targetPage + ": " + finalUrl);
            }
            else
            {
                Log.Error("PDF_Logic", "Modello HTML non trovato in: " + templatePath);
            }
        }
        catch (Exception ex)
        {
            Log.Error("PDF_Logic", "Errore: " + ex.Message);
        }
    }
}
