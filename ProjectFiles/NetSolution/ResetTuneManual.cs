using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.UI;
using FTOptix.HMIProject;
using FTOptix.NativeUI;
using FTOptix.CoreBase;
using FTOptix.Core;
using FTOptix.NetLogic;

public class ResetTuneManual : BaseNetLogic
{
    public override void Start()
    {
        // Codice all'apertura della pagina (non necessario qui)
    }

    public override void Stop()
    {
        // Nomi dei NodePointer configurati sulle proprietà del NetLogic
        string[] nomiPuntatori = {
            "Struttura_I03",
            "Struttura_I04",
            "Struttura_I05",
            "Struttura_I06",
            "Struttura_I07",
            "Struttura_I08",
            "Struttura_I09",
            "Struttura_I10"
        };

        foreach (string nomePuntatore in nomiPuntatori)
        {
            // 1. Recupera il valore del NodePointer (il NodeId della struttura)
            var puntatoreVar = LogicObject.GetVariable(nomePuntatore);
            if (puntatoreVar == null) continue;

            NodeId nodoIdStruttura = (NodeId)puntatoreVar.Value;
            if (nodoIdStruttura == null || nodoIdStruttura.IsEmpty) continue;

            // 2. Ottiene l'oggetto effettivo della struttura nel progetto
            IUANode struttura = InformationModel.Get(nodoIdStruttura);
            if (struttura == null) continue;

            // 3. Cerca i tag "Manual" e "Tune" dentro la struttura e li mette a false
            IUAVariable varManual = struttura.GetVariable("Manual");
            if (varManual != null)
            {
                varManual.Value = false;
            }

            IUAVariable varTune = struttura.GetVariable("Tune");
            if (varTune != null)
            {
                varTune.Value = false;
            }
        }
    }
}
