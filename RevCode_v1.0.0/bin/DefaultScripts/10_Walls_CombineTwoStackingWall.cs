# Combine two stacking walls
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
        UIDocument uidoc = uiApp.ActiveUIDocument;

        ICollection<ElementId> selectedIds = uidoc.Selection.GetElementIds();
        StringBuilder log = new StringBuilder();

        if (selectedIds == null || selectedIds.Count < 2)
        {
            string msg = "Please select at least 2 walls.";
            TaskDialog.Show("Combine Walls", msg);
            return msg;
        }

        List<Wall> walls = new List<Wall>();
        foreach (ElementId id in selectedIds)
        {
            Element e = doc.GetElement(id);
            Wall w = e as Wall;
            if (w != null)
            {
                walls.Add(w);
            }
        }

        if (walls.Count < 2)
        {
            string msg = "Please select at least 2 valid walls.";
            TaskDialog.Show("Combine Walls", msg);
            return msg;
        }

        List<Level> allLevels = new List<Level>();
        FilteredElementCollector levelCollector = new FilteredElementCollector(doc).OfClass(typeof(Level));
        foreach (Element e in levelCollector)
        {
            Level lvl = e as Level;
            if (lvl != null)
            {
                allLevels.Add(lvl);
            }
        }
        allLevels = allLevels.OrderBy(x => x.Elevation).ToList();

        Wall firstWall = walls[0];
        LocationCurve firstLoc = firstWall.Location as LocationCurve;
        if (firstLoc == null)
        {
            string msg = "First selected wall has no valid location curve.";
            TaskDialog.Show("Combine Walls", msg);
            return msg;
        }

        Line firstLine = firstLoc.Curve as Line;
        if (firstLine == null)
        {
            string msg = "Only straight walls are supported.";
            TaskDialog.Show("Combine Walls", msg);
            return msg;
        }

        WallType firstType = firstWall.WallType;
        bool firstFlipped = firstWall.Flipped;

        double minBaseElevation = double.MaxValue;
        double maxTopElevation = double.MinValue;

        for (int i = 0; i < walls.Count; i++)
        {
            Wall wall = walls[i];

            LocationCurve lc = wall.Location as LocationCurve;
            if (lc == null)
            {
                string msg = "One selected wall has no valid location curve.";
                TaskDialog.Show("Combine Walls", msg);
                return msg;
            }

            Line testLine = lc.Curve as Line;
            if (testLine == null)
            {
                string msg = "Only straight walls are supported.";
                TaskDialog.Show("Combine Walls", msg);
                return msg;
            }

            if (!IsSamePlanLine(firstLine, testLine))
            {
                string msg = "Selected walls are not on the same wall line in plan.";
                TaskDialog.Show("Combine Walls", msg);
                return msg;
            }

            double baseElevation;
            double topElevation;
            string errorMessage;

            if (!TryGetWallExtents(doc, wall, out baseElevation, out topElevation, out errorMessage))
            {
                TaskDialog.Show("Combine Walls", errorMessage);
                return errorMessage;
            }

            if (baseElevation < minBaseElevation)
            {
                minBaseElevation = baseElevation;
            }

            if (topElevation > maxTopElevation)
            {
                maxTopElevation = topElevation;
            }
        }

        Level lowestLevel = FindLevelByElevation(allLevels, minBaseElevation);
        Level highestLevel = FindLevelByElevation(allLevels, maxTopElevation);

        if (lowestLevel == null || highestLevel == null)
        {
            string msg = "Could not match combined wall extents to project levels. Make sure wall base/top offsets are zero.";
            TaskDialog.Show("Combine Walls", msg);
            return msg;
        }

        if (highestLevel.Elevation <= lowestLevel.Elevation)
        {
            string msg = "Invalid level range.";
            TaskDialog.Show("Combine Walls", msg);
            return msg;
        }

        double newHeight = highestLevel.Elevation - lowestLevel.Elevation;

        using (Transaction t = new Transaction(doc, "Combine Selected Walls"))
        {
            t.Start();

            List<ElementId> idsToDelete = new List<ElementId>();
            for (int i = 0; i < walls.Count; i++)
            {
                idsToDelete.Add(walls[i].Id);
            }

            doc.Delete(idsToDelete);

            Wall newWall = Wall.Create(
                doc,
                firstLine,
                firstType.Id,
                lowestLevel.Id,
                newHeight,
                0.0,
                false,
                false
            );

            Parameter pTopConstraint = newWall.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE);
            if (pTopConstraint != null && !pTopConstraint.IsReadOnly)
            {
                pTopConstraint.Set(highestLevel.Id);
            }

            Parameter pBaseOffset = newWall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET);
            if (pBaseOffset != null && !pBaseOffset.IsReadOnly)
            {
                pBaseOffset.Set(0.0);
            }

            Parameter pTopOffset = newWall.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET);
            if (pTopOffset != null && !pTopOffset.IsReadOnly)
            {
                pTopOffset.Set(0.0);
            }

            if (newWall.Flipped != firstFlipped)
            {
                try
                {
                    newWall.Flip();
                }
                catch
                {
                }
            }

            t.Commit();
        }

        log.AppendLine("Combine Walls - Success");
        log.AppendLine("Selected walls: " + walls.Count);
        log.AppendLine("New wall type: " + firstType.Name);
        log.AppendLine("Base level: " + lowestLevel.Name);
        log.AppendLine("Top level: " + highestLevel.Name);

        TaskDialog.Show("Combine Walls", log.ToString());
        return log.ToString();
    }

    private static bool TryGetWallExtents(Document doc, Wall wall, out double baseElevation, out double topElevation, out string errorMessage)
    {
        baseElevation = 0.0;
        topElevation = 0.0;
        errorMessage = "";

        Parameter pBaseConstraint = wall.get_Parameter(BuiltInParameter.WALL_BASE_CONSTRAINT);
        if (pBaseConstraint == null)
        {
            errorMessage = "A selected wall is missing Base Constraint.";
            return false;
        }

        Level baseLevel = doc.GetElement(pBaseConstraint.AsElementId()) as Level;
        if (baseLevel == null)
        {
            errorMessage = "A selected wall has an invalid Base Constraint.";
            return false;
        }

        double baseOffset = 0.0;
        Parameter pBaseOffset = wall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET);
        if (pBaseOffset != null)
        {
            baseOffset = pBaseOffset.AsDouble();
        }

        baseElevation = baseLevel.Elevation + baseOffset;

        Parameter pTopConstraint = wall.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE);
        if (pTopConstraint != null && pTopConstraint.AsElementId() != ElementId.InvalidElementId)
        {
            Level topLevel = doc.GetElement(pTopConstraint.AsElementId()) as Level;
            if (topLevel == null)
            {
                errorMessage = "A selected wall has an invalid Top Constraint.";
                return false;
            }

            double topOffset = 0.0;
            Parameter pTopOffset = wall.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET);
            if (pTopOffset != null)
            {
                topOffset = pTopOffset.AsDouble();
            }

            topElevation = topLevel.Elevation + topOffset;
            return true;
        }

        Parameter pUnconnectedHeight = wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM);
        if (pUnconnectedHeight == null)
        {
            errorMessage = "A selected wall has no valid top constraint or unconnected height.";
            return false;
        }

        topElevation = baseElevation + pUnconnectedHeight.AsDouble();
        return true;
    }

    private static Level FindLevelByElevation(List<Level> levels, double elevation)
    {
        double tolerance = 0.01;

        for (int i = 0; i < levels.Count; i++)
        {
            if (Math.Abs(levels[i].Elevation - elevation) <= tolerance)
            {
                return levels[i];
            }
        }

        return null;
    }

    private static bool IsSamePlanLine(Line line1, Line line2)
    {
        double tolerance = 0.01;

        XYZ a1 = new XYZ(line1.GetEndPoint(0).X, line1.GetEndPoint(0).Y, 0.0);
        XYZ b1 = new XYZ(line1.GetEndPoint(1).X, line1.GetEndPoint(1).Y, 0.0);
        XYZ a2 = new XYZ(line2.GetEndPoint(0).X, line2.GetEndPoint(0).Y, 0.0);
        XYZ b2 = new XYZ(line2.GetEndPoint(1).X, line2.GetEndPoint(1).Y, 0.0);

        bool sameDirection =
            a1.DistanceTo(a2) <= tolerance &&
            b1.DistanceTo(b2) <= tolerance;

        bool oppositeDirection =
            a1.DistanceTo(b2) <= tolerance &&
            b1.DistanceTo(a2) <= tolerance;

        return sameDirection || oppositeDirection;
    }
}