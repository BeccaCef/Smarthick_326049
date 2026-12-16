#region Using directives
using System;
using System.Threading.Tasks; // Aggiunto per utilizzare Task.Delay
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.UI;
using FTOptix.HMIProject;
using FTOptix.WebUI;
using FTOptix.NetLogic;
using FTOptix.CoreBase;
using FTOptix.NativeUI;
using FTOptix.Alarm;
using FTOptix.Recipe;
using FTOptix.DataLogger;
using FTOptix.EventLogger;
using FTOptix.SQLiteStore;
using FTOptix.Store;
using FTOptix.Report;
using FTOptix.OPCUAServer;
using FTOptix.Modbus;
using FTOptix.System;
using FTOptix.Retentivity;
using FTOptix.CommunicationDriver;
using FTOptix.Core;
#endregion

public class InizializingLanguage : BaseNetLogic
{
    public override void Start()
    {
        // Viene richiamata la funzione asincrona all'avvio
        UpdateSystem();
    }

    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }

    [ExportMethod]
    public async void UpdateSystem()
    {
        try
        {
            var measurementSystem = Project.Current.GetVariable("Model/Stored_Locale_Language_MS/NPE_StoredMeasurementSystemId").Value;

            // 1. Imposta la Locale Id
            Session.ActualLocaleId = Project.Current.GetVariable("Model/Stored_Locale_Language_MS/NPE_StoredLocaleId").Value;

            // 2. Attesa non bloccante di 500 ms per consentire il completamento dell'operazione
            //await Task.Delay(500);

            // 3. Imposta il sistema di misura e la lingua attuale
            Session.ActualLanguage = Project.Current.GetVariable("Model/Stored_Locale_Language_MS/NPE_StoredLanguageId").Value;
            Session.ActualMeasurementSystem = (MeasurementSystem)measurementSystem.Value;
            
        }
        catch (Exception ex)
        {
            Log.Error("InizializingLanguage", $"Errore durante l'aggiornamento del sistema: {ex.Message}");
        }
    }
}
