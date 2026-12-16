#region Using directives
using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using FTOptix.NativeUI;
using FTOptix.WebUI;
using FTOptix.UI;
using FTOptix.CoreBase;
using FTOptix.Alarm;
using FTOptix.Recipe;
using FTOptix.EventLogger;
using FTOptix.DataLogger;
using FTOptix.SQLiteStore;
using FTOptix.Store;
using FTOptix.Report;
using FTOptix.OPCUAServer;
using FTOptix.Modbus;
using FTOptix.Retentivity;
using FTOptix.CommunicationDriver;
using FTOptix.Core;
using FTOptix.AuditSigning;
using FTOptix.OPCUAClient;
using FTOptix.SerialPort;
using FTOptix.TwinCAT;
using FTOptix.S7TiaProfinet;
using FTOptix.RAEtherNetIP;
using FTOptix.System;
using FTOptix.ODBCStore;
#endregion

public class AlarmHistoryFilter : BaseNetLogic
{
    public override void Start()
    {
        // Inizializzo queste variabili all'accensione del pannello in modo da fare vedere una data sensata la prima volta che si usa il custom filter
        LogicObject.GetVariable("CustomFilter_FROM").Value = DateTime.Now.AddHours(-24);
		LogicObject.GetVariable("CustomFilter_TO").Value = DateTime.Now;
    }

    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }
[ExportMethod]
    public void UpdateFilterAlarmHistory()
	{
		LogicObject.GetVariable("To").Value = DateTime.Now;
        LogicObject.GetVariable("From").Value = DateTime.Now.AddHours(LogicObject.GetVariable("FilterHours").Value*-1);
		
	}
}
