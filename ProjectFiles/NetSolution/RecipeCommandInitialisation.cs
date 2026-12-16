#region Using directives
using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using FTOptix.WebUI;
using FTOptix.CoreBase;
using FTOptix.UI;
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
using System.Threading.Tasks;
using FTOptix.AuditSigning;
using FTOptix.SerialPort;
using FTOptix.ODBCStore;

#endregion

public class RecipeCommandInitialisation : BaseNetLogic
{
public override void Start()
{
    RunAsync();
}

private async void RunAsync()
{
    await Task.Delay(250); // Attendi mezzo secondo

        for (int i = 1; i <= 4; i++)
        {
            // Ottieni il valore della pistola corrente (dalla 1 alla 16)
            int stateGun = Project.Current.GetVariable($"Recipes/RecipeSchema/EditModel/Fam_selezione_pistola_{i}").Value;

            if (stateGun == 1 || stateGun == 3)
            {
                LogicObject.GetVariable($"Gun{i}Backw").Value = 1;
            }
            if (stateGun == 2 || stateGun == 3)
            {
                LogicObject.GetVariable($"Gun{i}Forw").Value = 1;
            }

            int stateWash = Project.Current.GetVariable($"Recipes/RecipeSchema/EditModel/Fam_selezione_pistole_WashMode").Value;

            if (stateWash == 2 || stateWash == 3)
            {
                LogicObject.GetVariable($"WashForw").Value = 1;
            }
}


}



    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }
}
