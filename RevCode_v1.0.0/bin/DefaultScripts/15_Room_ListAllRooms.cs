using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;   // ✅ REQUIRED for Room
using Autodesk.Revit.UI;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;

public static class GeneratedCommand
{
    public static string Execute(UIApplication uiApp)
    {
        Document doc = uiApp.ActiveUIDocument.Document;

        // Collect all placed Rooms
        IList<Room> rooms = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .Cast<Room>()
            .Where(r => r.Area > 0) // placed rooms only
            .ToList();

        if (rooms.Count == 0)
        {
            TaskDialog.Show("Rooms", "No placed rooms found in this project.");
            return "No rooms found.";
        }

        // Extract unique room names
        List<string> roomNames = rooms
            .Select(r => r.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct()
            .OrderBy(n => n)
            .ToList();

        // Build output
        StringBuilder sb = new StringBuilder();
        sb.AppendLine($"Total Unique Room Names: {roomNames.Count}");
        sb.AppendLine(new string('-', 30));

        foreach (string name in roomNames)
        {
            sb.AppendLine(name);
        }

        TaskDialog.Show("Room Names in Project", sb.ToString());

        return "Done.";
    }
}