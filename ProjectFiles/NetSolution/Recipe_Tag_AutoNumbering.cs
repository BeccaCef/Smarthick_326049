#region Using directives
using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using FTOptix.Alarm;
using FTOptix.UI;
using FTOptix.NativeUI;
using FTOptix.WebUI;
using FTOptix.Recipe;
using FTOptix.DataLogger;
using FTOptix.EventLogger;
using FTOptix.SQLiteStore;
using FTOptix.Store;
using FTOptix.Modbus;
using FTOptix.Retentivity;
using FTOptix.CoreBase;
using FTOptix.CommunicationDriver;
using FTOptix.Core;
using FTOptix.Report;
using FTOptix.System;
using FTOptix.OPCUAServer;
using FTOptix.AuditSigning;
using FTOptix.SerialPort;
using FTOptix.ODBCStore;
#endregion

public class Recipe_Tag_AutoNumbering : BaseNetLogic
{
    private Store myStore;
    private Table myTable;
    private object[,] resultSet;
    private string[] header;

    public override void Start()
    {
        // Recupera il database e la tabella
        myStore = Project.Current.Get<Store>("DataStores/Recipes");
        myTable = myStore.Tables.Get<Table>("RecipeSchema");
    }

    public override void Stop()
    {
        // Codice eseguito quando la logica si ferma
    }

    [ExportMethod]
    public void TrovaValoreLiberoTagRicetta()
    {
        try
        {
            // Recupera tutti i valori della colonna /Recipe_Tag ordinati
            myStore.Query("SELECT \"/Recipe_Tag\" FROM RecipeSchema WHERE \"/Recipe_Tag\" IS NOT NULL ORDER BY \"/Recipe_Tag\"", out header, out resultSet);

            // Se non ci sono risultati, imposta il primo valore libero a 0
            if (resultSet.GetLength(0) == 0)
            {
                LogicObject.GetVariable("RecipeIndex").Value = 0;
                return;
            }

            // Inizializza il valore atteso al minimo valore possibile, cioè 1
            int valoreAtteso = 1;

            // Itera sui risultati per trovare il primo valore mancante
            for (int i = 0; i < resultSet.GetLength(0); i++)
            {
                // Ottiene il valore corrente dalla colonna /Recipe_Tag
                int valoreCorrente = Convert.ToInt32(resultSet[i, 0]);

                // Se il valore atteso non corrisponde al valore corrente
                if (valoreCorrente > valoreAtteso)
                {
                    // Abbiamo trovato un buco nella sequenza, usa il valore atteso
                    LogicObject.GetVariable("RecipeIndex").Value = valoreAtteso;
                    return;
                }

                // Se il valore corrente è uguale a quello atteso, incrementa il valore atteso
                valoreAtteso = valoreCorrente + 1;
            }

            // Se non ci sono lacune, il prossimo valore libero è valoreAtteso
            LogicObject.GetVariable("RecipeIndex").Value = valoreAtteso;
        }
        catch (Exception ex)
        {
            Log.Error(LogicObject.BrowseName, "Errore durante la ricerca del valore libero in /Recipe_Tag: " + ex.Message);

            // In caso di errore, imposta RecipeIndex a -1 o gestisci l'errore in altro modo
            LogicObject.GetVariable("RecipeIndex").Value = -1;
        }
    }
}
