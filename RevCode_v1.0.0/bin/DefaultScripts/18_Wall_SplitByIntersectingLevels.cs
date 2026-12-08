# Split Wall by Levels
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

        StringBuilder log = new StringBuilder();

        ICollection<ElementId> selectedIds = uidoc.Selection.GetElementIds();
        if (selectedIds == null || selectedIds.Count == 0)
        {
            TaskDialog.Show("Split Walls by Levels", "Please select at least one wall.");
            return "No walls selected.";
        }

        List<Level> allLevels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => l.Elevation)
            .ToList();

        int processed = 0;
        int created = 0;
        int skipped = 0;

        using (Transaction t = new Transaction(doc, "Split Walls by Levels"))
        {
            t.Start();

            foreach (ElementId id in selectedIds)
            {
                Wall wall = doc.GetElement(id) as Wall;
                if (wall == null)
                {
                    skipped++;
                    continue;
                }

                LocationCurve locCurve = wall.Location as LocationCurve;
                if (locCurve == null)
                {
                    skipped++;
                    continue;
                }

                Curve wallCurve = locCurve.Curve;
                WallType wallType = wall.WallType;
                bool wasFlipped = wall.Flipped;

                Parameter pBaseConstraint = wall.get_Parameter(BuiltInParameter.WALL_BASE_CONSTRAINT);
                if (pBaseConstraint == null)
                {
                    skipped++;
                    continue;
                }

                Level baseLevel = doc.GetElement(pBaseConstraint.AsElementId()) as Level;
                if (baseLevel == null)
                {
                    skipped++;
                    continue;
                }

                double baseElevation = baseLevel.Elevation;

                Level topConstraintLevel = null;
                Parameter pTopConstraint = wall.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE);
                if (pTopConstraint != null)
                {
                    ElementId topId = pTopConstraint.AsElementId();
                    if (topId != ElementId.InvalidElementId)
                    {
                        topConstraintLevel = doc.GetElement(topId) as Level;
                    }
                }

                double topElevation = baseElevation;

                if (topConstraintLevel != null)
                {
                    topElevation = topConstraintLevel.Elevation;
                }
                else
                {
                    Parameter pUnconnectedHeight = wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM);
                    if (pUnconnectedHeight == null)
                    {
                        skipped++;
                        continue;
                    }

                    topElevation = baseElevation + pUnconnectedHeight.AsDouble();
                }

                List<Level> coveredLevels = allLevels
                    .Where(l => l.Elevation >= baseElevation - 1e-6 && l.Elevation <= topElevation + 1e-6)
                    .OrderBy(l => l.Elevation)
                    .ToList();

                if (coveredLevels.Count < 2)
                {
                    skipped++;
                    continue;
                }

                doc.Delete(wall.Id);

                for (int i = 0; i < coveredLevels.Count - 1; i++)
                {
                    Level lvlBase = coveredLevels[i];
                    Level lvlTop = coveredLevels[i + 1];

                    double height = lvlTop.Elevation - lvlBase.Elevation;
                    if (height <= 1e-6)
                        continue;

                    Wall newWall = Wall.Create(
                        doc,
                        wallCurve,
                        wallType.Id,
                        lvlBase.Id,
                        height,
                        0.0,
                        false,
                        false
                    );

                    // Set top constraint to next level
                    Parameter newTopConstraint = newWall.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE);
                    if (newTopConstraint != null && !newTopConstraint.IsReadOnly)
                    {
                        newTopConstraint.Set(lvlTop.Id);
                    }

                    // Base Offset = 0 only if writable
                    Parameter newBaseOffset = newWall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET);
                    if (newBaseOffset != null && !newBaseOffset.IsReadOnly)
                    {
                        newBaseOffset.Set(0.0);
                    }

                    // Top Offset = 0 only if writable
                    Parameter newTopOffset = newWall.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET);
                    if (newTopOffset != null && !newTopOffset.IsReadOnly)
                    {
                        newTopOffset.Set(0.0);
                    }

                    if (newWall.Flipped != wasFlipped)
                    {
                        try
                        {
                            newWall.Flip();
                        }
                        catch
                        {
                        }
                    }

                    created++;
                }

                processed++;
            }

            t.Commit();
        }

        log.AppendLine("Split Walls by Levels");
        log.AppendLine("Processed: " + processed);
        log.AppendLine("Created: " + created);
        log.AppendLine("Skipped: " + skipped);

        TaskDialog.Show("Result", log.ToString());
        return log.ToString();
    }
}
