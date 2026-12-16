#region Using directives
using FTOptix.Core;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using System.Linq;
using UAManagedCore;
using FTOptix.Report;
using FTOptix.ODBCStore;
using FTOptix.AuditSigning;
using FTOptix.SQLiteStore;
using FTOptix.Store;
using FTOptix.DataLogger;
using FTOptix.EventLogger;
using FTOptix.Recipe;
using FTOptix.System;
using FTOptix.OPCUAServer;
using FTOptix.UI;
using FTOptix.SerialPort;
#endregion

public class FavoriteObjectButtonLogic : BaseNetLogic
{
    public override void Start()
    {
        foreach (var child in Session.User.Children.OfType<FavoriteTab>()) {
            if (child.GetVariable("IdPage").Value == Owner.Owner.Owner.GetVariable("IdPage").Value) {
                Owner.Owner.Owner.GetVariable("Favorite").Value = child.GetVariable("Favorite").Value;
            }
        }     
    }

    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }
        [ExportMethod]
    public void ToggleFavorite() {
        var myUser = Session.User;
        // Check if we have this tab in the favorites list
        foreach (var child in Session.User.Children.OfType<FavoriteTab>()) {
            if (child.GetVariable("IdPage").Value == Owner.Owner.Owner.GetVariable("IdPage").Value) {
                    child.Delete();
                    return;
            }
        }
    }
}
