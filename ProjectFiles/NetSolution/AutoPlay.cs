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

public class AutoPlay : BaseNetLogic
{
    //WORKAROUND FATTO PERCHE' LA PROPRIETA AUTOPALY DEL VIDEO FUNZIONA MALE
    public override void Start()
    {
        DelayedPlayAction();
        DelayedStopAction();
        DelayedPlay2Action();
    }
    
    private async void DelayedPlayAction()
    {
        await Task.Delay(300); // Attende 500 millisecondi (mezzo secondo)
        LogicObject.GetVariable("Play").Value = !LogicObject.GetVariable("Play").Value;
            }

    private async void DelayedStopAction()
    {
        await Task.Delay(600); // Attende 300 millisecondi
        LogicObject.GetVariable("Stop").Value = true;
            }

    private async void DelayedPlay2Action()
    {
        await Task.Delay(900); // Attende 700 millisecondi (mezzo secondo)
        LogicObject.GetVariable("Play").Value = !LogicObject.GetVariable("Play").Value;
            }

    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }
}
