#region Using directives
using FTOptix.Core;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using FTOptix.UI;
using System.Linq;
using UAManagedCore;
using FTOptix.Report;
using FTOptix.ODBCStore;
using FTOptix.AuditSigning;
using System;
using FTOptix.SQLiteStore;
using FTOptix.Store;
using FTOptix.DataLogger;
using FTOptix.EventLogger;
using FTOptix.Recipe;
using FTOptix.System;
using FTOptix.OPCUAServer;
using FTOptix.SerialPort;
#endregion

public class FavoriteLogic : BaseNetLogic {
    public override void Start() {
        if (Session.User.Children.OfType<FavoriteTab>().Count() == 0) {
            var myLabel = InformationModel.Make<FTOptix.UI.Label>("NoTiles");
            myLabel.HorizontalAlignment = HorizontalAlignment.Center;
            myLabel.VerticalAlignment = VerticalAlignment.Center;
            myLabel.LocalizedText = new LocalizedText(myLabel.NodeId.NamespaceIndex, "NoFavorites");
            myLabel.TextHorizontalAlignment = TextHorizontalAlignment.Center;
            myLabel.TextVerticalAlignment = TextVerticalAlignment.Center;
            myLabel.Text = "Non è stato selezionato nessun preferito";
            Owner.Add(myLabel);
            }
        // Create tiles for this user
        TilesSetup();
    }

    public override void Stop() {
        // Insert code to be executed when the user-defined logic is stopped
    }

    private void TilesSetup() {
 //       Log.Debug("FavoritesLogic.TilesSetup", "Populating favorites page");
        var myUser = Session.User;
        var scrollViewRows = Owner.Get("PageLayout/ScrollView/Rows");
        // Delete all RowLayout in page (if any)
        foreach (var child in scrollViewRows.Children) {
            child.Delete();
        }
        int piecesCounter = 0;
        int rowsCounter = 0;
        // Generate all the tiles
        foreach (var child in myUser.Children.OfType<FavoriteTab>()) {
            if (piecesCounter % 5 == 0) {
                // Every four pieces we generate a new row
                rowsCounter++;
                var newRow = InformationModel.Make<RowLayout>($"Row{rowsCounter}");
                newRow.HorizontalAlignment = HorizontalAlignment.Stretch;
                newRow.VerticalAlignment = VerticalAlignment.Top;
                newRow.Height = -1;
                //newRow.LeftMargin = 16;
                //newRow.TopMargin = 16;
                scrollViewRows.Add(newRow);
            }
            // Add the new tile
            piecesCounter++;
            var newTile = InformationModel.Make<myFavoriteObject>($"Tile{piecesCounter}");
            newTile.GetVariable("IdPage").Value = child.GetVariable("IdPage").Value;
            newTile.GetVariable("Favorite").Value = child.GetVariable("Favorite").Value;
            newTile.GetVariable("PageDescription").Value = child.GetVariable("PageDescription").Value;
            scrollViewRows.Get($"Row{rowsCounter}").Add(newTile);
        }
    }
}
