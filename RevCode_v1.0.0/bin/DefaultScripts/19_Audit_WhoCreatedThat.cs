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
        UIDocument uiDoc = uiApp.ActiveUIDocument;
        Document doc = uiDoc.Document;

        try
        {
            Document targetDocument = doc;
            Element selectedElement = null;
            RevitLinkInstance linkInstance = null;
            string selectionSource = string.Empty;

            ICollection<ElementId> selectedIds =
                uiDoc.Selection.GetElementIds();

            // Use the current selection first.
            // This supports views, sheets, schedules and view templates
            // selected in the Project Browser before running the command.
            if (selectedIds.Count > 0)
            {
                if (selectedIds.Count > 1)
                {
                    string multipleSelectionMessage =
                        "Multiple items are currently selected." +
                        Environment.NewLine +
                        Environment.NewLine +
                        "Select only one element or one Project Browser item, " +
                        "then run the command again.";

                    TaskDialog.Show(
                        "Element Worksharing Information",
                        multipleSelectionMessage);

                    return multipleSelectionMessage;
                }

                ElementId selectedId = selectedIds.First();
                selectedElement = doc.GetElement(selectedId);
                selectionSource = "Current selection";
            }
            else
            {
                // Reference is Autodesk.Revit.DB.Reference.
                Reference selectedReference =
                    uiDoc.Selection.PickObject(
                        Autodesk.Revit.UI.Selection.ObjectType.PointOnElement,
                        "Select an element from the host model or a linked Revit model.");

                bool isLinkedElement =
                    selectedReference.LinkedElementId !=
                    ElementId.InvalidElementId;

                if (isLinkedElement)
                {
                    linkInstance =
                        doc.GetElement(selectedReference.ElementId)
                        as RevitLinkInstance;

                    if (linkInstance == null)
                    {
                        string linkError =
                            "The selected reference does not belong to a " +
                            "valid Revit link instance.";

                        TaskDialog.Show(
                            "Element Worksharing Information",
                            linkError);

                        return linkError;
                    }

                    targetDocument = linkInstance.GetLinkDocument();

                    if (targetDocument == null)
                    {
                        string unavailableLinkMessage =
                            "The selected Revit link is unloaded, or its " +
                            "linked document is unavailable.";

                        TaskDialog.Show(
                            "Element Worksharing Information",
                            unavailableLinkMessage);

                        return unavailableLinkMessage;
                    }

                    selectedElement =
                        targetDocument.GetElement(
                            selectedReference.LinkedElementId);

                    selectionSource = "Linked Revit model";
                }
                else
                {
                    selectedElement =
                        doc.GetElement(selectedReference.ElementId);

                    selectionSource = "Host Revit model";
                }
            }

            if (selectedElement == null)
            {
                string elementError =
                    "The selected element or Project Browser item could " +
                    "not be retrieved.";

                TaskDialog.Show(
                    "Element Worksharing Information",
                    elementError);

                return elementError;
            }

            StringBuilder output = new StringBuilder();

            output.AppendLine("ELEMENT INFORMATION");
            output.AppendLine("--------------------------------");
            output.AppendLine("Selection Source: " + selectionSource);
            output.AppendLine("Document: " + targetDocument.Title);

            if (linkInstance != null)
            {
                output.AppendLine(
                    "Link Instance: " + linkInstance.Name);
            }

            output.AppendLine(
                "Element ID: " + selectedElement.Id.Value);

            output.AppendLine(
                "Element Class: " + selectedElement.GetType().Name);

            output.AppendLine(
                "Category: " + GetCategoryName(selectedElement));

            output.AppendLine(
                "Element Name: " +
                GetElementDisplayName(
                    targetDocument,
                    selectedElement));

            AppendViewInformation(output, selectedElement);

            output.AppendLine();
            output.AppendLine("WORKSHARING INFORMATION");
            output.AppendLine("--------------------------------");

            if (!targetDocument.IsWorkshared)
            {
                output.AppendLine(
                    "The selected item's document is not workshared.");

                output.AppendLine(
                    "Creator and last-updated information is not " +
                    "available for non-workshared documents.");
            }
            else
            {
                WorksharingTooltipInfo worksharingInfo =
                    WorksharingUtils.GetWorksharingTooltipInfo(
                        targetDocument,
                        selectedElement.Id);

                output.AppendLine(
                    "Created By: " +
                    GetValueOrFallback(
                        worksharingInfo.Creator,
                        "Not available"));

                output.AppendLine(
                    "Last Updated By: " +
                    GetValueOrFallback(
                        worksharingInfo.LastChangedBy,
                        "Not available"));

                output.AppendLine(
                    "Current Owner: " +
                    GetValueOrFallback(
                        worksharingInfo.Owner,
                        "Not currently owned"));
            }

            string result = output.ToString();

            TaskDialog.Show(
                "Element Worksharing Information",
                result);

            return result;
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            string result = "Selection cancelled.";

            TaskDialog.Show(
                "Element Worksharing Information",
                result);

            return result;
        }
        catch (Exception ex)
        {
            string errorMessage =
                "Unable to retrieve worksharing information." +
                Environment.NewLine +
                Environment.NewLine +
                ex.Message;

            TaskDialog.Show(
                "Element Worksharing Information",
                errorMessage);

            return errorMessage;
        }
    }

    private static void AppendViewInformation(
        StringBuilder output,
        Element element)
    {
        View view = element as View;

        if (view == null)
        {
            return;
        }

        output.AppendLine("Browser Item Type: View");
        output.AppendLine("View Type: " + view.ViewType);
        output.AppendLine(
            "View Template: " + (view.IsTemplate ? "Yes" : "No"));

        ViewSheet sheet = view as ViewSheet;

        if (sheet != null)
        {
            output.AppendLine(
                "Sheet Number: " +
                GetValueOrFallback(
                    sheet.SheetNumber,
                    "Not available"));
        }

        ViewSchedule schedule = view as ViewSchedule;

        if (schedule != null)
        {
            output.AppendLine(
                "Schedule Type: " +
                (schedule.IsTitleblockRevisionSchedule
                    ? "Title block revision schedule"
                    : "Schedule"));
        }
    }

    private static string GetCategoryName(Element element)
    {
        if (element.Category != null &&
            !string.IsNullOrWhiteSpace(element.Category.Name))
        {
            return element.Category.Name;
        }

        if (element is View)
        {
            return "Views";
        }

        return "Not available";
    }

    private static string GetElementDisplayName(
        Document document,
        Element element)
    {
        View view = element as View;

        if (view != null &&
            !string.IsNullOrWhiteSpace(view.Name))
        {
            return view.Name;
        }

        if (!string.IsNullOrWhiteSpace(element.Name))
        {
            return element.Name;
        }

        ElementId typeId = element.GetTypeId();

        if (typeId != ElementId.InvalidElementId)
        {
            ElementType elementType =
                document.GetElement(typeId) as ElementType;

            if (elementType != null &&
                !string.IsNullOrWhiteSpace(elementType.Name))
            {
                return elementType.Name;
            }
        }

        return element.GetType().Name;
    }

    private static string GetValueOrFallback(
        string value,
        string fallback)
    {
        return string.IsNullOrWhiteSpace(value)
            ? fallback
            : value;
    }
}