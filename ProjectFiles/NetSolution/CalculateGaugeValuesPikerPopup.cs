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

public class CalculateGaugeValuesPikerPopup : BaseNetLogic
{
    DateTime DateTimeFrom;
    DateTime DateTimeTo;
    int HoursFrom;
    int HoursTo;
    int MinutesFrom;
    int MinutesTo;
    public override void Start()
    {
        // Insert code to be executed when the user-defined logic is started
    }

    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }
    [ExportMethod]
    public void InizializeGaugeValue()
    {
        DateTimeFrom=LogicObject.GetVariable("DateTimeFrom").Value;
        DateTimeTo=LogicObject.GetVariable("DateTimeTo").Value;
        HoursFrom = DateTimeFrom.Hour;
        HoursTo = DateTimeTo.Hour;
        MinutesFrom = DateTimeFrom.Minute;
        MinutesTo = DateTimeTo.Minute;
        LogicObject.GetVariable("HoursFrom").Value = HoursFrom;
        LogicObject.GetVariable("HoursTo").Value = HoursTo;
        LogicObject.GetVariable("MinutesFrom").Value = MinutesFrom;
        LogicObject.GetVariable("MinutesTo").Value = MinutesTo;
    }
}
