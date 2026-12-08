using Autodesk.Revit.DB;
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

        // Collect all curtain walls
        var curtainWalls = new FilteredElementCollector(doc)
            .OfClass(typeof(Wall))
            .Cast<Wall>()
            .Where(w =>
                w.WallType != null &&
                w.WallType.Kind == WallKind.Curtain)
            .ToList();

        double totalAreaInternal = 0.0;

        foreach (Wall wall in curtainWalls)
        {
            Parameter areaParam = wall.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED);
            if (areaParam != null && areaParam.HasValue)
            {
                totalAreaInternal += areaParam.AsDouble(); // internal units (ft²)
            }
        }

        // Convert internal units (ft²) to m²
        double totalAreaSqM = UnitUtils.ConvertFromInternalUnits(
            totalAreaInternal,
            UnitTypeId.SquareMeters);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Curtain Wall Area Summary");
        sb.AppendLine("--------------------------------");
        sb.AppendLine($"Number of Curtain Walls : {curtainWalls.Count}");
        sb.AppendLine($"Total Area              : {totalAreaSqM:F2} m²");
        sb.AppendLine($"(Internal Units)        : {totalAreaInternal:F2} ft²");

        TaskDialog.Show("Curtain Wall Area", sb.ToString());

        return "Curtain wall area calculated successfully.";
    }
}