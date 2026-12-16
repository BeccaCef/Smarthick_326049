// Definizione della classe che gestisce la logica per il caricamento della ricetta
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using FTOptix.Recipe;
using UAManagedCore;
using FTOptix.Report;
using FTOptix.System;
using FTOptix.OPCUAServer;
using FTOptix.UI;
using FTOptix.AuditSigning;
using FTOptix.SerialPort;
using FTOptix.ODBCStore;

// Definizione della classe che gestisce la logica per il caricamento della ricetta
public class MyRecipeLoader : BaseNetLogic
{
    // Variabile per mantenere il valore della ricetta
    public string SelectedRecipe;

    // Metodo chiamato all'avvio della logica
    public override void Start()
    {
        // Ottiene il valore iniziale dalla variabile "Recipe"
        UpdateSelectedRecipe();

        // Aggiunge un gestore per l'evento di cambiamento della variabile "Recipe"
        LogicObject.GetVariable("Recipe").VariableChange += SelectedRecipe_VariableChange;

        // Carica i dati della ricetta iniziale
        //LoadSelectedRecipeData();
    }


    // Gestore dell'evento quando la variabile "Recipe" cambia
    public void SelectedRecipe_VariableChange(object sender, VariableChangeEventArgs e)
    {
        // Aggiorna il valore della variabile "pippo"
        UpdateSelectedRecipe();
        // Ricarica i dati della ricetta
        LoadSelectedRecipeData();
    }

    [ExportMethod]
    // Gestore dell'evento quando la variabile "Recipe" cambia
    public void UpdateRecipeValues()
    {
        // Aggiorna il valore della variabile "pippo"
        UpdateSelectedRecipe();
        // Ricarica i dati della ricetta
        LoadSelectedRecipeData();
    }



    // Metodo per aggiornare il valore di pippoValue
    private void UpdateSelectedRecipe()
    {
        SelectedRecipe = LogicObject.GetVariable("Recipe").Value;
    }

    // Metodo per caricare i dati della ricetta selezionata
    private void LoadSelectedRecipeData()
    {
        // Verifica se il valore � valido
        if (SelectedRecipe == null)
            return;

        // Recupera l'editor dello schema della ricetta
        //var recipeSchemaEditor = Owner;
        // Ottiene la variabile che rappresenta lo schema della ricetta
        var recipeSchemaVariable = LogicObject.GetVariable("RecipeSchema");
        // Verifica se la variabile esiste
        if (recipeSchemaVariable == null)
            return;

        // Ottiene il NodeId dello schema della ricetta
        var recipeSchemaNodeId = (NodeId)recipeSchemaVariable.Value.Value;

        // Recupera l'oggetto dello schema della ricetta dal modello delle informazioni
        var recipeSchemaObject = (RecipeSchema)InformationModel.Get(recipeSchemaNodeId);
        // Verifica se l'oggetto � stato trovato
        if (recipeSchemaObject == null)
            return;

        // Ottiene il nodo del modello di modifica dello schema della ricetta
        var editModelNode = recipeSchemaObject.GetObject("EditModel");
        // Verifica se il nodo di modifica esiste
        if (editModelNode == null)
            return;

        // Copia i dati dalla ricetta selezionata nello store al nodo del modello di modifica
        recipeSchemaObject.CopyFromStoreRecipe(SelectedRecipe.ToString(), editModelNode.NodeId, CopyErrorPolicy.BestEffortCopy);
    }

    // Metodo chiamato quando la logica deve fermarsi
    public override void Stop()
    {
        // Rimuove il gestore dell'evento di cambiamento della variabile "Recipe"
        LogicObject.GetVariable("Recipe").VariableChange -= SelectedRecipe_VariableChange;
    }
}
