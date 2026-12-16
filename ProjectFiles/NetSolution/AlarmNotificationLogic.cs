#region Using directives
using System;
using CoreBase = FTOptix.CoreBase;
using FTOptix.HMIProject;
using UAManagedCore;
using System.Linq;
using UAManagedCore.Logging;
using FTOptix.NetLogic;
using FTOptix.OPCUAServer;
using FTOptix.Store;
using FTOptix.SQLiteStore;
using FTOptix.WebUI;
using FTOptix.DataLogger;
using FTOptix.Recipe;
using FTOptix.Report;
using FTOptix.ODBCStore;
using FTOptix.AuditSigning;
using FTOptix.Alarm;
using FTOptix.EventLogger;
using FTOptix.System;
using FTOptix.UI;
using FTOptix.SerialPort;
#endregion

public class AlarmNotificationLogic : BaseNetLogic
{
    public override void Start()
    {
        var model = Project.Current.Get("Model");
        if (model == null)
        {
            Log.Error("AlarmNotificationLogic", "Unable to get model Object");
        }

        var context = model.Context;

        affinityId = context.AssignAffinityId();

        RegisterObserverOnLocalizedAlarmsContainer(context);
        RegisterObserverOnSessionLocaleIdChanged(context);
        RegisterObserverOnLocalizedAlarmsObject(context);
    }
[ExportMethod]
    public void InitializeAlarmObserver()
    {
        if (alarmsNotificationObserver != null)
        {
            alarmsNotificationObserver.Initialize();
        }
        else
        {
            Log.Error("AlarmNotificationLogic", "alarmsNotificationObserver is null. Cannot initialize.");
        }
    }
    public override void Stop()
    {
        alarmEventRegistration?.Dispose();
        alarmEventRegistration2?.Dispose();
        localeIdRegistration?.Dispose();

        alarmEventRegistration = null;
        alarmEventRegistration2 = null;
        localeIdRegistration = null;
        alarmsNotificationObserver = null;
        retainedAlarmsObjectObserver = null;
    }

    public void RegisterObserverOnLocalizedAlarmsObject(IContext context)
    {
        var retainedAlarms = context.GetNode(FTOptix.Alarm.Objects.RetainedAlarms);
        if(retainedAlarms == null)
        {
            Log.Info("AlarmNotificationLogic", "Missing retained alarms");
            return;
        }

        retainedAlarmsObjectObserver = new RetainedAlarmsObjectObserver((ctx) => RegisterObserverOnLocalizedAlarmsContainer(ctx));

        // observe ReferenceAdded of localized alarm containers
        alarmEventRegistration2 = retainedAlarms.RegisterEventObserver(
            retainedAlarmsObjectObserver, EventType.ForwardReferenceAdded, affinityId);
    }

    public void RegisterObserverOnLocalizedAlarmsContainer(IContext context)
    {
        var retainedAlarms = context.GetNode(FTOptix.Alarm.Objects.RetainedAlarms);
        if(retainedAlarms == null)
        {
            Log.Info("AlarmNotificationLogic", "Missing retained alarms");
            return;
        }
        var localizedAlarmsVariable = retainedAlarms.GetVariable("LocalizedAlarms");

        if (localizedAlarmsVariable.Value == null)
            return;

        var localizedAlarmsNodeId = (NodeId)localizedAlarmsVariable.Value;
        IUANode localizedAlarmsContainer = null;
        if (!localizedAlarmsNodeId.IsEmpty)
            localizedAlarmsContainer = context.GetNode(localizedAlarmsNodeId);

        if (alarmEventRegistration != null)
        {
            alarmEventRegistration.Dispose();
            alarmEventRegistration = null;
        }

        alarmsNotificationObserver = new AlarmsNotificationObserver(LogicObject);
        alarmsNotificationObserver.Initialize();

        alarmEventRegistration = localizedAlarmsContainer?.RegisterEventObserver(
            alarmsNotificationObserver,
            EventType.ForwardReferenceAdded | EventType.ForwardReferenceRemoved, affinityId);
    }

    public void RegisterObserverOnSessionLocaleIdChanged(IContext context)
    {
        var currentSessionLocaleId = context.Sessions.CurrentSessionInfo.SessionObject.Children["ActualLocaleId"];

        localeIdChangedObserver = new CallbackVariableChangeObserver((IUAVariable variable, UAValue newValue, UAValue oldValue, uint[] a, ulong aa) =>
        {
            RegisterObserverOnLocalizedAlarmsContainer(context);
        });

        localeIdRegistration = currentSessionLocaleId.RegisterEventObserver(
            localeIdChangedObserver, EventType.VariableValueChanged, affinityId);
    }

    private class RetainedAlarmsObjectObserver : IReferenceObserver
    {
        public RetainedAlarmsObjectObserver(Action<IContext> action)
        {
            registrationCallback = action;
        }

        public void OnReferenceAdded(IUANode sourceNode, IUANode targetNode, NodeId referenceTypeId, ulong senderId)
        {
            var localeId = targetNode.Context.Sessions.CurrentSessionHandler.ActualLocaleId;
            if (String.IsNullOrEmpty(localeId))
                localeId = "en-US";

            if (targetNode.BrowseName == localeId)
                registrationCallback(targetNode.Context);
        }

        public void OnReferenceRemoved(IUANode sourceNode, IUANode targetNode, NodeId referenceTypeId, ulong senderId)
        {
        }

        private Action<IContext> registrationCallback;
    }

    private class AlarmsNotificationObserver : IReferenceObserver
    {
        public AlarmsNotificationObserver(IUANode logicNode)
        {
            this.logicNode = logicNode;
        }

        public void Initialize()
        {
            retainedAlarmsCount = logicNode.GetVariable("AlarmCount");
            lastAlarm = logicNode.GetVariable("LastAlarm");

           IContext context = logicNode.Context;
			var retainedAlarms = context.GetNode(FTOptix.Alarm.Objects.RetainedAlarms);
			var localizedAlarmsVariable = retainedAlarms.GetVariable("LocalizedAlarms");
			var localizedAlarmsNodeId = (NodeId)localizedAlarmsVariable.Value;
			IUANode localizedAlarmsContainer = null;

			var myAlarms = Project.Current.GetObject("Alarms");
            var CountSeverity1 = logicNode.GetVariable("CountSeverity_1").Value = 0;
            var CountSeverity2 = logicNode.GetVariable("CountSeverity_2").Value = 0;
            var CountSeverity3 = logicNode.GetVariable("CountSeverity_3").Value = 0;

            if (localizedAlarmsNodeId != null && !localizedAlarmsNodeId.IsEmpty)
			{
                localizedAlarmsContainer = context.GetNode(localizedAlarmsNodeId);
				foreach (var localizedAlarmsContainerChild in localizedAlarmsContainer.Children)
				{
					foreach (Cefla_DigitalAlarm Allarme in myAlarms.Children)
					{
						if (localizedAlarmsContainerChild.BrowseName == Allarme.BrowseName)
						{
                            if (Allarme.Severity==1){
                                CountSeverity1++;
                            }
                            if (Allarme.Severity==2){
                                CountSeverity2++;
                            }
                            if (Allarme.Severity==3){
                                CountSeverity3++;
                            }

							//Log.Info("l'allarme " + localizedAlarmsContainerChild.BrowseName + " ha severity [" + Allarme.Severity + "].");
							
						}

                    }
                    //DigitalAlarm myDigitalAlarm = (DigitalAlarm)localizedAlarmsContainerChild;
                    //Log.Info("nome allarme attivo: " + myDigitalAlarm.BrowseName.ToString() + "-- Severity: " + myDigitalAlarm.Severity.ToString());
                }
            }
            logicNode.GetVariable("CountSeverity_1").Value = CountSeverity1;
            logicNode.GetVariable("CountSeverity_2").Value = CountSeverity2;
            logicNode.GetVariable("CountSeverity_3").Value = CountSeverity3;

			if (localizedAlarmsContainer == null)
			{
				retainedAlarmsCount.Value = 0;
				lastAlarm.Value = NodeId.Empty;
				return;
			}

            var children = localizedAlarmsContainer.Children.ToArray();

			//Conteggio originale
			
            retainedAlarmsCount.Value = children.Length;
			

			//miei esperimenti:
			/*var myAlarms = Project.Current.GetObject("Alarms");
			retainedAlarmsCount.Value = 0;
			foreach ( var child in children)
			{
				if child.Severity = 
			}
			*/


            if (children.Any())
				lastAlarm.Value = children.Last()?.NodeId ?? NodeId.Empty;
			else
				lastAlarm.Value = NodeId.Empty;
        }

        public void OnReferenceAdded(IUANode sourceNode, IUANode targetNode, NodeId referenceTypeId, ulong senderId)
        {
            ++retainedAlarmsCount.Value;

            lastAlarm.Value = targetNode.NodeId;
        }

        public void OnReferenceRemoved(IUANode sourceNode, IUANode targetNode, NodeId referenceTypeId, ulong senderId)
        {
            IContext context = logicNode.Context;
            var retainedAlarms = context.GetNode(FTOptix.Alarm.Objects.RetainedAlarms);
            var localizedAlarmsVariable = retainedAlarms.GetVariable("LocalizedAlarms");
            var localizedAlarmsNodeId = (NodeId)localizedAlarmsVariable.Value;
            IUANode localizedAlarmsContainer = null;
            if (localizedAlarmsNodeId != null && !localizedAlarmsNodeId.IsEmpty)
                localizedAlarmsContainer = context.GetNode(localizedAlarmsNodeId);

            if (localizedAlarmsContainer == null)
            {
                retainedAlarmsCount.Value = 0;
                lastAlarm.Value = NodeId.Empty;
                return;
            }

            var children = localizedAlarmsContainer.Children.ToArray();
            retainedAlarmsCount.Value = children.Length;
            if (children.Any())
                lastAlarm.Value = children.Last()?.NodeId ?? NodeId.Empty;
            else
                lastAlarm.Value = NodeId.Empty;
        }

        private IUAVariable retainedAlarmsCount;
        private IUAVariable lastAlarm;
        private IUANode logicNode;
    }

    private uint affinityId = 0;
    private AlarmsNotificationObserver alarmsNotificationObserver;
    private RetainedAlarmsObjectObserver retainedAlarmsObjectObserver;
    private IEventRegistration alarmEventRegistration;
    private IEventRegistration alarmEventRegistration2;
    private IEventRegistration localeIdRegistration;
    private IEventObserver localeIdChangedObserver;


 
}
