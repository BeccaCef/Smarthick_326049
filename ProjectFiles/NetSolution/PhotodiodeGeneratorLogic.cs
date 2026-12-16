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
using System.Threading;
using System.Threading.Tasks;
using FTOptix.AuditSigning;
using FTOptix.SerialPort;
using FTOptix.ODBCStore;

#endregion

public class PhotodiodeGeneratorLogic : BaseNetLogic
{   
 //codice per creare oggetti custom a runtime
public override void Start()
{
    myDelayedTask = new DelayedTask(GenerateLeds, 250, LogicObject);
    myDelayedTask.Start();
}
public override void Stop()
{
    myDelayedTask.Dispose();
}

[ExportMethod]
public void GenerateLeds()
{
    for (int i = 0; i < LogicObject.GetVariable("MaxSensors").Value; i++)
        {
            //creazione a DesignTime di un tipo di oggetto custom derivato dal tipo base Led
            var mioLed = InformationModel.MakeObject((i+1).ToString(), Project.Current.Get("UI/Widget/SingleSensor_StaticBar").NodeId);

            //per modificare le proprietà native del led lo posso castare al tipo base Led
 //           var test = (Led)mioLed;
//            test.Color = Colors.Red;

            //per accedere alle proprietà aggiuntive del led custom uso questa sintassi
            mioLed.GetVariable("index").Value = i;
            
            Owner.Add(mioLed);
        }
}
private DelayedTask myDelayedTask;
}


