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
        UIDocument uidoc = uiApp.ActiveUIDocument;
        Document doc = uidoc.Document;
        View view = doc.ActiveView;

        ICollection<ElementId> selectedIds = uidoc.Selection.GetElementIds();

        if (selectedIds == null || selectedIds.Count == 0)
        {
            string noSelectionMsg = "Please select one or more Grid lines first.";
            TaskDialog.Show("Flip Grid Bubble Position", noSelectionMsg);
            return noSelectionMsg;
        }

        List<Grid> grids = selectedIds
            .Select(id => doc.GetElement(id))
            .OfType<Grid>()
            .ToList();

        if (grids.Count == 0)
        {
            string noGridMsg = "No Grid lines found in the current selection.";
            TaskDialog.Show("Flip Grid Bubble Position", noGridMsg);
            return noGridMsg;
        }

        int flippedCount = 0;
        int skippedCount = 0;
        StringBuilder details = new StringBuilder();

        using (Transaction tx = new Transaction(doc, "Flip Selected Grid Bubble Position"))
        {
            tx.Start();

            foreach (Grid grid in grids)
            {
                try
                {
                    bool end0Visible = false;
                    bool end1Visible = false;

                    try
                    {
                        end0Visible = grid.IsBubbleVisibleInView(DatumEnds.End0, view);
                    }
                    catch
                    {
                        end0Visible = false;
                    }

                    try
                    {
                        end1Visible = grid.IsBubbleVisibleInView(DatumEnds.End1, view);
                    }
                    catch
                    {
                        end1Visible = false;
                    }

                    // Case 1: Bubble currently at End0 only -> move to End1
                    if (end0Visible && !end1Visible)
                    {
                        grid.HideBubbleInView(DatumEnds.End0, view);
                        grid.ShowBubbleInView(DatumEnds.End1, view);
                    }
                    // Case 2: Bubble currently at End1 only -> move to End0
                    else if (!end0Visible && end1Visible)
                    {
                        grid.HideBubbleInView(DatumEnds.End1, view);
                        grid.ShowBubbleInView(DatumEnds.End0, view);
                    }
                    // Case 3: Both bubbles visible -> keep End1 only
                    else if (end0Visible && end1Visible)
                    {
                        grid.HideBubbleInView(DatumEnds.End0, view);
                        grid.ShowBubbleInView(DatumEnds.End1, view);
                    }
                    // Case 4: No bubble visible -> show End1
                    else
                    {
                        grid.ShowBubbleInView(DatumEnds.End1, view);
                    }

                    flippedCount++;
                }
                catch (Exception ex)
                {
                    skippedCount++;
                    details.AppendLine("Skipped Grid " + grid.Id.IntegerValue + ": " + ex.Message);
                }
            }

            tx.Commit();
        }

        string result =
            "Grid bubble flip completed." + Environment.NewLine +
            "Flipped: " + flippedCount + Environment.NewLine +
            "Skipped: " + skippedCount;

        if (details.Length > 0)
        {
            result += Environment.NewLine + Environment.NewLine + details.ToString();
        }

        TaskDialog.Show("Flip Grid Bubble Position", result);

        return result;
    }
}