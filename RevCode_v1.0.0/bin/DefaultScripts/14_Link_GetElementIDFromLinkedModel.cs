using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System;
using System.Text;

public static class GeneratedCommand
{
    public static string Execute(UIApplication uiApp)
    {
        UIDocument uiDoc = uiApp.ActiveUIDocument;
        Document doc = uiDoc.Document;

        try
        {
            // Pick an element from a linked model
            Reference reference = uiDoc.Selection.PickObject(
                ObjectType.LinkedElement,
                "Select an element from a linked model");

            // Host model: Revit link instance
            ElementId linkInstanceId = reference.ElementId;
            RevitLinkInstance linkInstance =
                doc.GetElement(linkInstanceId) as RevitLinkInstance;

            if (linkInstance == null)
                return "Selected element is not from a Revit link.";

            // Linked model document
            Document linkDoc = linkInstance.GetLinkDocument();

            // Linked element Id (actual Id inside the linked model)
            ElementId linkedElementId = reference.LinkedElementId;
            Element linkedElement = linkDoc.GetElement(linkedElementId);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("✅ Linked Element Selected");
            sb.AppendLine("----------------------------------");
            sb.AppendLine($"Link Instance Id (Host): {linkInstanceId.IntegerValue}");
            sb.AppendLine($"Linked Element Id: {linkedElementId.IntegerValue}");
            sb.AppendLine($"Linked Document: {linkDoc.Title}");
            sb.AppendLine($"Element Name: {linkedElement?.Name}");

            TaskDialog.Show("Linked Element Info", sb.ToString());

            return "Done.";
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            return "Selection cancelled.";
        }
        catch (Exception ex)
        {
            TaskDialog.Show("Error", ex.Message);
            return "Error.";
        }
    }
}