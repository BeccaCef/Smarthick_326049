#region Using directives
using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.UI;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using FTOptix.CoreBase;
using FTOptix.NativeUI;
using FTOptix.WebUI;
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

public class DelayActionScript : BaseNetLogic
{
    [ExportMethod]
    public async void ExecuteAfterDelay()
    {
        // Attendi x millisecondi
        await Task.Delay(750);

        // Esempio: impostare una variabile
        LogicObject.GetVariable("VariableToModify").Value = Project.Current.GetVariable("Model/DateTime").Value;
    }
}
