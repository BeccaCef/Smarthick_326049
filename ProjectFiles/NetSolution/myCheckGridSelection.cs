#region Using directives
using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.HMIProject;
using FTOptix.Retentivity;
using FTOptix.NativeUI;
using FTOptix.UI;
using FTOptix.Core;
using FTOptix.CoreBase;
using FTOptix.NetLogic;
using FTOptix.Alarm;
using FTOptix.Store;
using FTOptix.SQLiteStore;
using FTOptix.WebUI;
using FTOptix.DataLogger;
using FTOptix.Recipe;
using FTOptix.Report;
using FTOptix.ODBCStore;
using FTOptix.AuditSigning;
using FTOptix.EventLogger;
using FTOptix.System;
using FTOptix.OPCUAServer;
using FTOptix.SerialPort;
#endregion

public class myCheckGridSelection : BaseNetLogic
{
    public override void Start()
    {
        myDataGrid = InformationModel.Get<DataGrid>(LogicObject.Children.Get<NodePointer>("DataGrid").Value);

        if (((DataGrid)myDataGrid).UISelectedItem != null)
            LogicObject.Children.GetVariable("ItemSelected").Value = true;
        else
            LogicObject.Children.GetVariable("ItemSelected").Value = false;


        myDataGrid.OnUserSelectionChanged += MyDataGrid_OnUserSelectionChanged;

    }

    private void MyDataGrid_OnUserSelectionChanged(object sender, UserSelectionChangedEvent e)
    {
        if (((DataGrid)sender).UISelectedItem != null)
            LogicObject.Children.GetVariable("ItemSelected").Value = true;
        else
            LogicObject.Children.GetVariable("ItemSelected").Value = false;

    }


    public override void Stop()
    {
        myDataGrid.OnUserSelectionChanged -= MyDataGrid_OnUserSelectionChanged;
    }

    DataGrid myDataGrid;
}
