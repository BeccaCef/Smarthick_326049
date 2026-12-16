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
#endregion

public class myQuery : BaseNetLogic
{
    private Store myStore;
    private Table myTable;
    private object[,] resultSet;
    private string[] header;

    public override void Start()
    {
        // Inizializza lo Store e la Tabella
        myStore = Project.Current.Get<Store>("DataStores/Recipes");
        myTable = myStore.Tables.Get<Table>("RecipeSchema");
    }

    public override void Stop()
    {
        // Codice eseguito quando la logica personalizzata viene fermata
    }

   [ExportMethod]
public void GetColumnValue()
{
    string Name = LogicObject.GetVariable("RecipeName").Value;
    //Log.Info(Name);

    try
    {
        // Query per ottenere il valore della colonna "/Recipe_Tag"
        myStore.Query($"SELECT \"/Recipe_Tag\" FROM RecipeSchema WHERE Name = '{Name}'", out header, out resultSet);

        // Controlla se ci sono risultati per /Recipe_Tag
        if (resultSet.GetLength(0) == 0)
        {
            Log.Info(LogicObject.BrowseName, "Nessun risultato trovato per la query su /Recipe_Tag.");
        }
        else
        {
            for (int i = 0; i < resultSet.GetLength(0); i++)
            {
                string pippo = resultSet[i, 0]?.ToString();
                LogicObject.GetVariable("NumRic").Value = pippo;
            }
        }

        // Query per ottenere il valore della colonna "/CreationDate"
        myStore.Query($"SELECT \"/CreationDate\" FROM RecipeSchema WHERE Name = '{Name}'", out header, out resultSet);

        // Controlla se ci sono risultati per /CreationDate
        if (resultSet.GetLength(0) == 0)
        {
            Log.Info(LogicObject.BrowseName, "Nessun risultato trovato per la query su /CreationDate.");
        }
        else
        {
            for (int i = 0; i < resultSet.GetLength(0); i++)
            {
                string CreationDateString = resultSet[i, 0]?.ToString();
                LogicObject.GetVariable("CreationDate").Value = CreationDateString;

    /*            if (DateTime.TryParse(CreationDateString, out DateTime CreationDate))
                {
                    LogicObject.GetVariable("CreationDate").Value = CreationDate;
                }
                else
                {
                    Log.Error(LogicObject.BrowseName, "Errore nella conversione di /CreationDate in DateTime.");
                }
    */        }
        }

        // Aggiunta: Query per ottenere il valore della colonna "/Favorite"
        myStore.Query($"SELECT \"/Favorite\" FROM RecipeSchema WHERE Name = '{Name}'", out header, out resultSet);

        // Controlla se ci sono risultati per /Favorite
        if (resultSet.GetLength(0) == 0)
        {
            Log.Info(LogicObject.BrowseName, "Nessun risultato trovato per la query su /Favorite.");
        }
        else
        {
            for (int i = 0; i < resultSet.GetLength(0); i++)
            {
                bool favoriteValue = Convert.ToBoolean(resultSet[i, 0]);
                // Assegna il valore della colonna "/Favorite" alla variabile "Favorite"
                LogicObject.GetVariable("Favorite").Value = favoriteValue;
            }
        }
    }
    catch (Exception ex)
    {
        Log.Error(LogicObject.BrowseName, "Errore durante l'esecuzione della query: " + ex.Message);
    }
    finally
    {
        //Log.Info(LogicObject.BrowseName, "Operazione di accesso al database completata.");
    }
}


    [ExportMethod]
public void ToggleFavorite()
{
    // Ottieni il valore della variabile "RecipeName"
    string name = LogicObject.GetVariable("RecipeName").Value;

    try
    {
        // 1. Recupera il valore attuale della colonna /Favorite
        myStore.Query($"SELECT \"/Favorite\" FROM RecipeSchema WHERE Name = '{name}'", out header, out resultSet);

        if (resultSet.GetLength(0) == 0)
        {
            Log.Info(LogicObject.BrowseName, "Nessun risultato trovato per la query su /Favorite.");
            return;
        }

        // 2. Ottieni il valore attuale di /Favorite
        bool currentFavoriteValue = Convert.ToBoolean(resultSet[0, 0]);
        

        // 3. Inverti il valore (toggle)
        bool newFavoriteValue = !currentFavoriteValue;
        
        // 4. Esegui la query di aggiornamento per impostare il nuovo valore
        myStore.Query($"UPDATE RecipeSchema SET \"/Favorite\" = {(newFavoriteValue ? 1 : 0)} WHERE Name = '{name}'", out header, out resultSet);

        
    }
    catch (Exception ex)
    {
        Log.Error(LogicObject.BrowseName, "Errore durante l'esecuzione del toggle di /Favorite: " + ex.Message);
    }
    finally
    {
       // Log.Info(LogicObject.BrowseName, "Operazione di toggle su /Favorite completata.");
    }
}

    [ExportMethod]
public void ToggleIsFactory()
{
    // Ottieni il valore della variabile "RecipeName"
    string name = LogicObject.GetVariable("RecipeName").Value;

    try
    {
        // 1. Recupera il valore attuale della colonna /IsFactory
        myStore.Query($"SELECT \"/IsFactory\" FROM RecipeSchema WHERE Name = '{name}'", out header, out resultSet);

        if (resultSet.GetLength(0) == 0)
        {
            Log.Info(LogicObject.BrowseName, "Nessun risultato trovato per la query su /IsFactory.");
            return;
        }

        // 2. Ottieni il valore attuale di /IsFactory
        bool currentIsFactoryValue = Convert.ToBoolean(resultSet[0, 0]);

        // 3. Inverti il valore (toggle)
        bool newIsFactoryValue = !currentIsFactoryValue;

        // 4. Esegui la query di aggiornamento per impostare il nuovo valore
        myStore.Query($"UPDATE RecipeSchema SET \"/IsFactory\" = {(newIsFactoryValue ? 1 : 0)} WHERE Name = '{name}'", out header, out resultSet);
    }
    catch (Exception ex)
    {
        Log.Error(LogicObject.BrowseName, "Errore durante l'esecuzione del toggle di /IsFactory: " + ex.Message);
    }
    finally
    {
        // Log.Info(LogicObject.BrowseName, "Operazione di toggle su /IsFactory completata.");
    }
}

    [ExportMethod]
    public void CountRows()
    {
        // Variabile per memorizzare il conteggio delle righe
        int rowCount = 0;

        try
        {
            // Esegui la query di conteggio delle righe
            myStore.Query("SELECT COUNT(*) AS RowCount FROM RecipeSchema", out header, out resultSet);

            if (resultSet.GetLength(0) == 0)
            {
                Log.Info(LogicObject.BrowseName, "Nessun risultato trovato per il conteggio delle righe.");
                return;
            }

            // Ottieni il conteggio delle righe dalla query
            rowCount = Convert.ToInt32(resultSet[0, 0]);
            
            LogicObject.GetVariable("rowCount").Value = rowCount;
            
            // Log del risultato
            //Log.Info(LogicObject.BrowseName, $"Numero di righe nella tabella RecipeSchema: {rowCount}");
        }
        catch (Exception ex)
        {
            Log.Error(LogicObject.BrowseName, "Errore durante il conteggio delle righe: " + ex.Message);
        }
        finally
        {
            // Puoi utilizzare la variabile `rowCount` in altre operazioni se necessario
        }
    }
 [ExportMethod]
    public void SelectRecipeID()
{
    try
    {
        // 1. Ottieni il nome della ricetta (Input)
        string name = Project.Current.GetVariable("Model/RemoteRecipeVar/RecipeName").Value;
        
        // Preparazione variabili per la query
        object[,] resultSet;
        string[] header;

        // 2. Esegui la query
        // Nota: Assicurati che la colonna si chiami davvero "/Recipe_Tag" (con lo slash)
        myStore.Query($"SELECT \"/Recipe_Tag\" FROM RecipeSchema WHERE Name = '{name}'", out header, out resultSet);

        // Controllo se ho trovato risultati
        if (resultSet == null || resultSet.GetLength(0) == 0)
        {
            Log.Warning(LogicObject.BrowseName, $"Nessun RecipeID trovato per la ricetta: {name}");
            return;
        }

        // 3. Ottieni il valore dal database
        // Consiglio ToInt32 invece di ToInt16 per evitare overflow se l'ID cresce
        int foundId = Convert.ToInt16(resultSet[0, 0]);

        // 4. SCRITTURA: Aggiorna la variabile Optix (Output)
        var recipeIdVar = Project.Current.GetVariable("Model/RecipeID");
        if (recipeIdVar != null)
        {
            recipeIdVar.Value = foundId; // Qui aggiorniamo effettivamente Optix
            Log.Info(LogicObject.BrowseName, $"RecipeID aggiornato a: {foundId}");
        }
        else
        {
            Log.Error(LogicObject.BrowseName, "Variabile di destinazione RecipeID non trovata nel LogicObject.");
        }

    }
    catch (Exception ex)
    {
        // Log dell'errore specifico
        Log.Error(LogicObject.BrowseName, "Errore durante il recupero del RecipeID: " + ex.Message);
    }
    // Il finally è stato rimosso perché non necessario
}

[ExportMethod]
    public void OttieniNomeRicetta()
    {
        // 1. Dichiara e valorizza qui l'ID della ricetta (sostituisci 0 con il tuo valore o la logica di lettura)
        int IdRicettaPLC = LogicObject.GetVariable("FindName_IdRicipePLC").Value; 
        
        // 2. Dichiara la variabile dove appoggiare il nome della ricetta
        string NomeRicetta = string.Empty;

        try
        {
            // Recupera il database (se si trova dentro la cartella DataStores, usa "DataStores/Recipes")
            var myStore = Project.Current.Get<Store>("DataStores/Recipes");

            // Controlla che il database esista e sia pronto
            if (myStore == null || myStore.Status != StoreStatus.Online)
            {
                Log.Warning("GestioneRicette", "Il database Recipes non è online o il percorso è errato.");
                return;
            }

            // Crea ed esegue la query SQL
            string queryString = $"SELECT Name FROM RecipeSchema WHERE \"/Recipe_Tag\" = {IdRicettaPLC}";
            string[] header;
            object[,] resultSet;

            myStore.Query(queryString, out header, out resultSet);

            // Se la query restituisce almeno una riga, salva il risultato nella variabile
            if (resultSet != null && resultSet.GetLength(0) > 0)
            {
                NomeRicetta = resultSet[0, 0].ToString();
                Log.Info("GestioneRicette", $"Ricetta trovata: '{NomeRicetta}'");

            }
            else
            {
                NomeRicetta = "Non trovata";
                Log.Warning("GestioneRicette", $"Nessuna ricetta presente con ID {IdRicettaPLC}");
            }
            LogicObject.GetVariable("FindName_RecipeName").Value = NomeRicetta; // Aggiorna la variabile in Optix
        }
        catch (Exception ex)
        {
            NomeRicetta = "Errore Query";
            Log.Error("GestioneRicette", $"Errore durante la query: {ex.Message}");
        }
        
        // A questo punto puoi usare la variabile NomeRicetta per ciò che ti serve
    }
    
    [ExportMethod]
    public void OttieniIdRicetta()
    {
        // 1. Leggi il nome della ricetta dalla variabile di input
        string NomeRicetta = LogicObject.GetVariable("FindID_RecipeName").Value; 
        
        // 2. Dichiara la variabile dove appoggiare l'ID della ricetta (Int16 in C# è 'short')
        short IdRicetta = 0;

        // Se la stringa è vuota, inutile fare la query
        if (string.IsNullOrEmpty(NomeRicetta))
        {
            Log.Warning("GestioneRicette", "Il nome ricetta in input è vuoto.");
            LogicObject.GetVariable("FindID_IdRicipe").Value = IdRicetta;
            return;
        }

        try
        {
            // Recupera il database
            var myStore = Project.Current.Get<Store>("DataStores/Recipes");

            // Controlla che il database esista e sia pronto
            if (myStore == null || myStore.Status != StoreStatus.Online)
            {
                Log.Warning("GestioneRicette", "Il database Recipes non è online o il percorso è errato.");
                return;
            }

            // Crea ed esegue la query SQL
            string queryString = $"SELECT \"/Recipe_Tag\" FROM RecipeSchema WHERE Name = '{NomeRicetta}'";
            string[] header;
            object[,] resultSet;

            myStore.Query(queryString, out header, out resultSet);

            // Se la query restituisce almeno una riga, salva il risultato
            if (resultSet != null && resultSet.GetLength(0) > 0)
            {
                // Converte il risultato in Int16 (short)
                IdRicetta = Convert.ToInt16(resultSet[0, 0]);
                Log.Info("GestioneRicette", $"ID trovato: {IdRicetta} per la ricetta '{NomeRicetta}'");
            }
            else
            {
                // La query non ha prodotto risultati
                Log.Warning("GestioneRicette", $"Nessun ID trovato per la ricetta '{NomeRicetta}'");
            }
            
            // Aggiorna la variabile di output in Optix
            LogicObject.GetVariable("FindID_IdRicipe").Value = IdRicetta; 
        }
        catch (Exception ex)
        {
            // In caso di errore imposta l'ID a 0 per sicurezza e logga l'errore
            LogicObject.GetVariable("FindID_IdRicipe").Value = (short)0;
            Log.Error("GestioneRicette", $"Errore durante la query per l'ID: {ex.Message}");
        }
    }
}
