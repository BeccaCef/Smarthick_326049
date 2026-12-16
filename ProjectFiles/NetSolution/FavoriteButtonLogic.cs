#region Using directives
using FTOptix.Core;
using FTOptix.HMIProject;
using FTOptix.NetLogic;
using System.Linq;
using UAManagedCore;
#endregion

public class FavoriteButtonLogic : BaseNetLogic
{
    public override void Start()
    {
        foreach (var child in Session.User.Children.OfType<FavoriteTab>())
        {
            if (child.GetVariable("IdPage").Value == LogicObject.GetVariable("IdPage").Value)
            {
                LogicObject.GetVariable("Favorite").Value = child.GetVariable("Favorite").Value;
            }
        }
    }

    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }
    [ExportMethod]
    public void ToggleFavorite()
    {
        var myUser = Session.User;
        // Check if we have this tab in the favorites list
        foreach (var child in Session.User.Children.OfType<FavoriteTab>())
        {
            if (child.GetVariable("IdPage").Value == LogicObject.GetVariable("IdPage").Value)
            {
                child.Delete();
                return;
            }
        }
        // Create the new favorite object and add it to the user
        var newFav = InformationModel.Make<FavoriteTab>(NodeId.Random(1).ToString());
        newFav.GetVariable("IdPage").Value = LogicObject.GetVariable("IdPage").Value;
        newFav.GetVariable("Favorite").Value = LogicObject.GetVariable("Favorite").Value;
        newFav.GetVariable("PageDescription").Value = (LocalizedText)LogicObject.GetVariable("PageDescription").Value;
        myUser.Add(newFav);
    }

    [ExportMethod]
    public void InitFavouriteVar()
    {
        LogicObject.GetVariable("Favorite").Value = 0;
        foreach (var child in Session.User.Children.OfType<FavoriteTab>())
        {
            if (child.GetVariable("IdPage").Value == LogicObject.GetVariable("IdPage").Value)
            {
                LogicObject.GetVariable("Favorite").Value = child.GetVariable("Favorite").Value;
            }
        }
    }
}
