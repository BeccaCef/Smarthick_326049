#region Using directives
using UAManagedCore;
using FTOptix.NetLogic;
using System.Collections.Generic;
#endregion

public class Permanent : BaseNetLogic
{
    readonly List<IUAVariable> variables = [];

    /// <summary>
    /// RemoteVariableSynchronizer is a helper class that allows you to synchronize the values of remote variables 
    /// with local variables. It can be used to read and write values from/to remote variables, 
    /// and it can also be used to subscribe to changes in the values of remote variables.
    /// </summary>
    private RemoteVariableSynchronizer variableSynchronizer;
    public override void Start()
    {
        /// The script loop on the children of the LogicObject and adds all the variables to the RemoteVariableSynchronizer.
        foreach (var child in LogicObject.Children)
        {
            // Log the child's browse name for debugging purposes
            Log.Info($"Child: {child.BrowseName}");
            if (child is IUAVariable variable)
            {
                // Log the variable's browse name for debugging purposes
                Log.Info($"Variable: {variable.BrowseName}");

                // Add the variable to the list of variables
                variables.Add(variable);
            }
        }

        // Initialize the RemoteVariableSynchronizer
        variableSynchronizer = new RemoteVariableSynchronizer();

        // Add all the variables to the RemoteVariableSynchronizer
        foreach (var variable in variables)
        {
            // Log the variable's browse name for debugging purposes
            Log.Info($"Adding variable: {variable.BrowseName}");

            // Add the variable to the RemoteVariableSynchronizer
            variableSynchronizer.Add(variable);
        }
    }

    public override void Stop()
    {
        // Insert code to be executed when the user-defined logic is stopped
    }
}
