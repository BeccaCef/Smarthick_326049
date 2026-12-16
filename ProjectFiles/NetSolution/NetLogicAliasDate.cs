using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using FTOptix.UI;
using FTOptix.NativeUI;
using FTOptix.CoreBase;
using FTOptix.Core;

public class NetLogicAliasDate : BaseNetLogic
{
    // Dichiariamo le variabili a livello di classe per poterle usare sia in Start che in Stop
    private IUAVariable varGiorno;
    private IUAVariable varMese;
    private IUAVariable varAnno;
    private IUAVariable varOra;
    private IUAVariable varMinuti;
    private IUAVariable varStartDateMod;

    public override void Start()
    {
        // 1. Recupero delle variabili dal pannello
        varGiorno = LogicObject.Owner.GetVariable("Day");
        varMese = LogicObject.Owner.GetVariable("Month");
        varAnno = LogicObject.Owner.GetVariable("Year");
        varOra = LogicObject.Owner.GetVariable("Hour");
        varMinuti = LogicObject.Owner.GetVariable("Minute");

        InizializzaValoriCorrenti();
        InizializzaPosizioniScrollView();

        // 2. Sottoscrizione all'evento "VariableChange"
        // Ogni volta che una di queste variabili cambia, verrà richiamato il metodo OnVariableChanged
        if (varGiorno != null) varGiorno.VariableChange += OnVariableChanged;
        if (varMese != null) varMese.VariableChange += OnVariableChanged;
        if (varAnno != null) varAnno.VariableChange += OnVariableChanged;
        if (varOra != null) varOra.VariableChange += OnVariableChanged;
        if (varMinuti != null) varMinuti.VariableChange += OnVariableChanged;

        // 3. Eseguiamo la funzione una prima volta all'apertura del pannello per inizializzare l'Alias
        CostruisciData();
    }

    public override void Stop()
    {
        if (varGiorno != null) varGiorno.VariableChange -= OnVariableChanged;
        if (varMese != null) varMese.VariableChange -= OnVariableChanged;
        if (varAnno != null) varAnno.VariableChange -= OnVariableChanged;
        if (varOra != null) varOra.VariableChange -= OnVariableChanged;
        if (varMinuti != null) varMinuti.VariableChange -= OnVariableChanged;
    }


   private void InizializzaValoriCorrenti()
    {
    // 1. Recupero il nodo Alias dal pannello (Owner) e lo converto in variabile
    var nodoAlias = LogicObject.Owner.GetAlias("AliasDate") as IUAVariable;

    // 2. Imposto una data di default (salvagente in caso l'Alias sia nullo)
    DateTime oraIniziale = DateTime.Now;

    // 3. Se l'Alias esiste e ha un valore valido, sovrascrivo l'oraIniziale con il suo valore
    if (nodoAlias != null && nodoAlias.Value != null)
    {
        oraIniziale = (DateTime)nodoAlias.Value;
    }

    // 4. Assegno i componenti della data estratta alle variabili
    if (varGiorno != null) varGiorno.Value = oraIniziale.Day;
    if (varMese != null) varMese.Value = oraIniziale.Month;
    if (varAnno != null) varAnno.Value = oraIniziale.Year;
    if (varOra != null) varOra.Value = oraIniziale.Hour;
    if (varMinuti != null) varMinuti.Value = oraIniziale.Minute;
    }

    public void InizializzaPosizioniScrollView()
    {
        // Parametri di calcolo
        int buttonHeight = 30;
        int annoPartenza = 2015;

        var modelFolder = Project.Current.Get("Model/ScrollviewDateTimeSelection");
        if (modelFolder == null)
        {
            Log.Error("NetLogicAliasDate", "Cartella 'ScrollviewDateTimeSelection' non trovata nel Model.");
            return;
        }
        
        // ORE E MINUTI (Valore * 30)
        var posHourVar = modelFolder.GetVariable("PosYHour");
        if (posHourVar != null && varOra != null) 
            posHourVar.Value = (int)varOra.Value * buttonHeight;

        var posMinuteVar = modelFolder.GetVariable("PosYMinute");
        if (posMinuteVar != null && varMinuti != null) 
            posMinuteVar.Value = (int)varMinuti.Value * buttonHeight;

        // GIORNI E MESI (Valore * 30 - 30)
        var posDayVar = modelFolder.GetVariable("PosYDay");
        if (posDayVar != null && varGiorno != null) 
            posDayVar.Value = ((int)varGiorno.Value * buttonHeight) - buttonHeight;

        var posMonthVar = modelFolder.GetVariable("PosYMonth");
        if (posMonthVar != null && varMese != null) 
            posMonthVar.Value = ((int)varMese.Value * buttonHeight) - buttonHeight;

        // ANNI (Valore - 2015) * 30
        var posYearVar = modelFolder.GetVariable("PosYYear");
        if (posYearVar != null && varAnno != null) 
            posYearVar.Value = ((int)varAnno.Value - annoPartenza) * buttonHeight;

        Log.Info("NetLogicAliasDate", "Posizioni ScrollView allineate alla data dell'Alias.");
    }
   
    private void OnVariableChanged(object sender, VariableChangeEventArgs e)
    {
        // Quando una qualsiasi variabile cambia, ricostruiamo la data
        CostruisciData();
    }

    private void CostruisciData()
    {
        try
        {
            var nodoAlias = LogicObject.Owner.GetAlias("AliasDate") as IUAVariable;

            if (varGiorno == null || varMese == null || varAnno == null || varOra == null || varMinuti == null || nodoAlias == null)
            {
                return; 
            }

            int giorno = varGiorno.Value;
            int mese = varMese.Value;
            int anno = varAnno.Value;
            int ora = varOra.Value;
            int minuti = varMinuti.Value;

            // Controllo validità per evitare crash se i valori in fase di digitazione sono sballati
            if (anno < 1 || mese < 1 || mese > 12 || giorno < 1 || giorno > 31 || ora < 0 || ora > 23 || minuti < 0 || minuti > 59)
            {
                return;
            }

            // Costruzione e assegnazione
            DateTime dataDefinitiva = new DateTime(anno, mese, giorno, ora, minuti, 0);
            nodoAlias.Value = dataDefinitiva;
        }
        catch (Exception)
        {
            // Silenziamo l'errore per evitare crash durante inserimenti parziali (es. se l'utente digita "31" a Novembre)
        }
    }
}
