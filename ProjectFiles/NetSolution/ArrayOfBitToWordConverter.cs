#region Using directives
using System;
using UAManagedCore;
using OpcUa = UAManagedCore.OpcUa;
using FTOptix.HMIProject;
using FTOptix.Retentivity;
using FTOptix.UI;
using FTOptix.NativeUI;
using FTOptix.CoreBase;
using FTOptix.Core;
using FTOptix.NetLogic;
using FTOptix.Modbus;
using FTOptix.CommunicationDriver;
using FTOptix.AuditSigning;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using FTOptix.SerialPort;
using FTOptix.ODBCStore;
#endregion

public class ArrayOfBitToWordConverter : BaseNetLogic
{
    private IUAVariable arrayOfBool;
    private List<IUAVariable> words;


    public override void Start()
    {
        words = [];
        arrayOfBool = LogicObject.GetVariable("ArrayOfBool");
        foreach (var childrenVariable in LogicObject.GetNodesByType<IUAVariable>().Where(x => x.BrowseName.StartsWith("Word")))
        {
            if (childrenVariable.BrowseName == "ArrayOfBool")
                continue;

            if (childrenVariable.BrowseName.StartsWith("Word"))
            {
                childrenVariable.VariableChange += OnWordChanged;
                words.Add(childrenVariable);
            }
        }
        arrayOfBool.VariableChange += OnArrayOfBoolChanged;
    }

    public override void Stop()
    {
       try
        {
            arrayOfBool.VariableChange -= OnArrayOfBoolChanged;
            foreach (var word in words)
            {
                word.VariableChange -= OnWordChanged;
            }
        }
        catch (Exception ex)
        {
            Log.Error("ArrayOfBitToWordConverter", $"Error during Stop: {ex.Message}");
        }
    }

    private void OnArrayOfBoolChanged(object sender, VariableChangeEventArgs e)
    {
        UpdateWords();
    }

    private void OnWordChanged(object sender, VariableChangeEventArgs e)
    {
        UpdateArray();
    }

    private void UpdateWords()
    {
        try
        {
            Log.Info(LogicObject.BrowseName, "entrato Update words");
            var boolArray = (bool[])arrayOfBool.Value;
            for (int i = 0; i < words.Count; i++)
            {
                short wordValue = 0;
                for (int j = 0; j < 16; j++)
                {
                    if (boolArray[i * 16 + j])
                    {
                        wordValue |= (short)(1 << j);
                    }
                }
                words[i].Value = wordValue;
            }
        }
        catch (Exception ex)
        {
            Log.Error("ArrayOfBitToWordConverter", $"Error in UpdateWords: {ex.Message}");
        }
    }

    [ExportMethod]
    public void UpdateArray()
    {
        Log.Info(LogicObject.BrowseName, "entrato update array");
        var boolArray = new bool[16 * words.Count];
        try
        {
            for (int i = 0; i < words.Count; i++)
            {
                short wordValue = (short)words[i].Value;
                for (int j = 0; j < 16; j++)
                {
                    boolArray[i * 16 + j] = (wordValue & (1 << j)) != 0;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("ArrayOfBitToWordConverter", $"Error in UpdateArray: {ex.Message}");
        }
        arrayOfBool.Value = boolArray;
    }
}
