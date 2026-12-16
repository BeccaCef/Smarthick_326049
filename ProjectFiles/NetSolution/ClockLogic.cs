#region Using directives
using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.HMIProject;
using FTOptix.NativeUI;
using FTOptix.Alarm;
using FTOptix.NetLogic;
using FTOptix.UI;
using FTOptix.CoreBase;
using FTOptix.Recipe;
using FTOptix.DataLogger;
using FTOptix.EventLogger;
using FTOptix.SQLiteStore;
using FTOptix.Store;
using FTOptix.Report;
using FTOptix.Retentivity;
using FTOptix.Core;
using FTOptix.System;
using FTOptix.WebUI;
using FTOptix.OPCUAServer;
using FTOptix.ODBCStore;
using FTOptix.AuditSigning;
using FTOptix.SerialPort;
#endregion

public class ClockLogic : BaseNetLogic
{
	public override void Start()
	{
		periodicTask = new PeriodicTask(UpdateTime, 1000, LogicObject);
		periodicTask.Start();
		
	}

	public override void Stop()
	{
		periodicTask.Dispose();
		periodicTask = null;
	}

	private void UpdateTime()
	{
		LogicObject.GetVariable("Time").Value = DateTime.Now;
		LogicObject.GetVariable("UTCTime").Value = DateTime.UtcNow;
		LogicObject.GetVariable("TimeString").Value = DateTime.Now.ToString("dd MMMM yyyy HH:mm:ss");
		LogicObject.GetVariable("TimeForFile").Value = DateTime.Now.Day.ToString() + "_" + DateTime.Now.Month.ToString() + "_" + DateTime.Now.Year.ToString() + "_" + DateTime.Now.Hour.ToString() + "_" + DateTime.Now.Minute.ToString() + "_" + DateTime.Now.Second.ToString();
		LogicObject.GetVariable("Second").Value = (short)DateTime.Now.Second;
		LogicObject.GetVariable("TimeStringShort").Value = DateTime.Now.ToString("dd/MM/yy HH:mm");

	}

	private PeriodicTask periodicTask;
}
