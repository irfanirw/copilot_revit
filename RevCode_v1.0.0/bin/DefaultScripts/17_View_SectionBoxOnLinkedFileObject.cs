using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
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

        try
        {
            // Select multiple elements from one or more linked models.
            IList<Reference> pickedRefs = uidoc.Selection.PickObjects(
                ObjectType.LinkedElement,
                "Select linked elements, then click Finish to create a combined section box view."
            );

            if (pickedRefs == null || pickedRefs.Count == 0)
            {
                string result = "No linked elements were selected.";
                TaskDialog.Show("GeneratedCommand", result);
                return result;
            }

            List<XYZ> allHostPoints = new List<XYZ>();
            List<SelectedLinkedElementInfo> selectedElements =
                new List<SelectedLinkedElementInfo>();

            List<string> skippedElements = new List<string>();

            foreach (Reference pickedRef in pickedRefs)
            {
                RevitLinkInstance linkInstance =
                    doc.GetElement(pickedRef.ElementId) as RevitLinkInstance;

                if (linkInstance == null)
                {
                    skippedElements.Add(
                        "Reference " + pickedRef.ElementId.Value +
                        ": Revit link instance was not found."
                    );

                    continue;
                }

                Document linkDoc = linkInstance.GetLinkDocument();

                if (linkDoc == null)
                {
                    skippedElements.Add(
                        linkInstance.Name +
                        ": Linked document is unloaded or unavailable."
                    );

                    continue;
                }

                Element linkedElement =
                    linkDoc.GetElement(pickedRef.LinkedElementId);

                if (linkedElement == null)
                {
                    skippedElements.Add(
                        linkInstance.Name +
                        ", element " + pickedRef.LinkedElementId.Value +
                        ": Element could not be retrieved."
                    );

                    continue;
                }

                BoundingBoxXYZ linkedBbox =
                    linkedElement.get_BoundingBox(null);

                if (linkedBbox == null)
                {
                    skippedElements.Add(
                        linkInstance.Name +
                        ", element " + pickedRef.LinkedElementId.Value +
                        ": No valid bounding box."
                    );

                    continue;
                }

                Transform linkTransform = linkInstance.GetTotalTransform();

                /*
                 * A BoundingBoxXYZ can have its own transform.
                 * First convert each bounding-box corner using the bounding-box
                 * transform, then convert it from linked-model coordinates into
                 * host-model coordinates.
                 */
                foreach (XYZ localCorner in GetBoundingBoxCorners(linkedBbox))
                {
                    XYZ linkedDocumentPoint =
                        linkedBbox.Transform.OfPoint(localCorner);

                    XYZ hostDocumentPoint =
                        linkTransform.OfPoint(linkedDocumentPoint);

                    allHostPoints.Add(hostDocumentPoint);
                }

                selectedElements.Add(
                    new SelectedLinkedElementInfo
                    {
                        LinkName = linkInstance.Name,
                        ElementId = pickedRef.LinkedElementId.Value,
                        CategoryName = linkedElement.Category != null
                            ? linkedElement.Category.Name
                            : "No Category"
                    }
                );
            }

            if (selectedElements.Count == 0 || allHostPoints.Count == 0)
            {
                string result =
                    "None of the selected linked elements had a usable bounding box.";

                if (skippedElements.Count > 0)
                {
                    result +=
                        "\n\nSkipped selections:\n" +
                        string.Join("\n", skippedElements.Select(x => "• " + x));
                }

                TaskDialog.Show("GeneratedCommand", result);
                return result;
            }

            XYZ min = new XYZ(
                allHostPoints.Min(p => p.X),
                allHostPoints.Min(p => p.Y),
                allHostPoints.Min(p => p.Z)
            );

            XYZ max = new XYZ(
                allHostPoints.Max(p => p.X),
                allHostPoints.Max(p => p.Y),
                allHostPoints.Max(p => p.Z)
            );

            // Padding in Revit internal units.
            // 1 foot is approximately 304.8 mm.
            double padding = 1.0;

            BoundingBoxXYZ sectionBox = new BoundingBoxXYZ
            {
                Transform = Transform.Identity,
                Min = new XYZ(
                    min.X - padding,
                    min.Y - padding,
                    min.Z - padding
                ),
                Max = new XYZ(
                    max.X + padding,
                    max.Y + padding,
                    max.Z + padding
                )
            };

            // Prevent invalid or extremely thin section boxes.
            sectionBox = EnsureMinimumSize(sectionBox, 0.5);

            View3D newView = null;
            string viewName = string.Empty;

            using (Transaction transaction = new Transaction(
                doc,
                "Create Section Box View from Multiple Linked Elements"))
            {
                transaction.Start();

                ViewFamilyType viewFamilyType =
                    new FilteredElementCollector(doc)
                        .OfClass(typeof(ViewFamilyType))
                        .Cast<ViewFamilyType>()
                        .FirstOrDefault(
                            x => x.ViewFamily == ViewFamily.ThreeDimensional
                        );

                if (viewFamilyType == null)
                {
                    throw new InvalidOperationException(
                        "No 3D ViewFamilyType was found in this project."
                    );
                }

                newView = View3D.CreateIsometric(
                    doc,
                    viewFamilyType.Id
                );

                if (newView == null)
                {
                    throw new InvalidOperationException(
                        "Revit failed to create the new 3D view."
                    );
                }

                newView.IsSectionBoxActive = true;
                newView.SetSectionBox(sectionBox);

                List<string> distinctLinkNames = selectedElements
                    .Select(x => x.LinkName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                string linkPart;

                if (distinctLinkNames.Count == 1)
                {
                    linkPart = CleanName(distinctLinkNames[0]);
                }
                else
                {
                    linkPart = "MultipleLinks_" + distinctLinkNames.Count;
                }

                string baseName =
                    "bx_" +
                    linkPart +
                    "_" +
                    selectedElements.Count +
                    "_Elements";

                viewName = GetUniqueViewName(doc, baseName);
                newView.Name = viewName;

                TransactionStatus status = transaction.Commit();

                if (status != TransactionStatus.Committed)
                {
                    throw new InvalidOperationException(
                        "The transaction could not be committed."
                    );
                }
            }

            // Open the newly created 3D view.
            if (newView != null)
            {
                try
                {
                    uidoc.ActiveView = newView;
                }
                catch
                {
                    // The view was created successfully even if Revit does not
                    // permit changing the active view in the current context.
                }
            }

            int distinctLinkCount = selectedElements
                .Select(x => x.LinkName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();

            StringBuilder resultBuilder = new StringBuilder();

            resultBuilder.AppendLine("Created new 3D section box view:");
            resultBuilder.AppendLine(viewName);
            resultBuilder.AppendLine();
            resultBuilder.AppendLine(
                "Included elements: " + selectedElements.Count
            );
            resultBuilder.AppendLine(
                "Linked models: " + distinctLinkCount
            );

            foreach (
                IGrouping<string, SelectedLinkedElementInfo> linkGroup
                in selectedElements
                    .GroupBy(x => x.LinkName)
                    .OrderBy(x => x.Key))
            {
                resultBuilder.AppendLine();
                resultBuilder.AppendLine(linkGroup.Key);

                foreach (
                    SelectedLinkedElementInfo item
                    in linkGroup.OrderBy(x => x.ElementId))
                {
                    resultBuilder.AppendLine(
                        "  ID " +
                        item.ElementId +
                        " | " +
                        item.CategoryName
                    );
                }
            }

            if (skippedElements.Count > 0)
            {
                resultBuilder.AppendLine();
                resultBuilder.AppendLine(
                    "Skipped selections: " + skippedElements.Count
                );

                foreach (string skippedElement in skippedElements)
                {
                    resultBuilder.AppendLine("  " + skippedElement);
                }
            }

            string finalResult = resultBuilder.ToString().TrimEnd();

            TaskDialog.Show("GeneratedCommand", finalResult);
            return finalResult;
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            string result = "Selection cancelled.";
            TaskDialog.Show("GeneratedCommand", result);
            return result;
        }
        catch (Exception ex)
        {
            string result = "Error: " + ex.Message;
            TaskDialog.Show("GeneratedCommand", result);
            return result;
        }
    }

    private static List<XYZ> GetBoundingBoxCorners(BoundingBoxXYZ boundingBox)
    {
        XYZ min = boundingBox.Min;
        XYZ max = boundingBox.Max;

        return new List<XYZ>
        {
            new XYZ(min.X, min.Y, min.Z),
            new XYZ(max.X, min.Y, min.Z),
            new XYZ(min.X, max.Y, min.Z),
            new XYZ(max.X, max.Y, min.Z),
            new XYZ(min.X, min.Y, max.Z),
            new XYZ(max.X, min.Y, max.Z),
            new XYZ(min.X, max.Y, max.Z),
            new XYZ(max.X, max.Y, max.Z)
        };
    }

    private static BoundingBoxXYZ EnsureMinimumSize(
        BoundingBoxXYZ boundingBox,
        double minimumSize)
    {
        XYZ min = boundingBox.Min;
        XYZ max = boundingBox.Max;

        double dx = max.X - min.X;
        double dy = max.Y - min.Y;
        double dz = max.Z - min.Z;

        if (dx < minimumSize)
        {
            double center = (min.X + max.X) * 0.5;

            min = new XYZ(
                center - minimumSize * 0.5,
                min.Y,
                min.Z
            );

            max = new XYZ(
                center + minimumSize * 0.5,
                max.Y,
                max.Z
            );
        }

        if (dy < minimumSize)
        {
            double center = (min.Y + max.Y) * 0.5;

            min = new XYZ(
                min.X,
                center - minimumSize * 0.5,
                min.Z
            );

            max = new XYZ(
                max.X,
                center + minimumSize * 0.5,
                max.Z
            );
        }

        if (dz < minimumSize)
        {
            double center = (min.Z + max.Z) * 0.5;

            min = new XYZ(
                min.X,
                min.Y,
                center - minimumSize * 0.5
            );

            max = new XYZ(
                max.X,
                max.Y,
                center + minimumSize * 0.5
            );
        }

        return new BoundingBoxXYZ
        {
            Transform = Transform.Identity,
            Min = min,
            Max = max
        };
    }

    private static string GetUniqueViewName(
        Document doc,
        string baseName)
    {
        HashSet<string> existingNames =
            new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate)
                .Select(v => v.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!existingNames.Contains(baseName))
        {
            return baseName;
        }

        int suffix = 1;

        while (existingNames.Contains(baseName + "_" + suffix))
        {
            suffix++;
        }

        return baseName + "_" + suffix;
    }

    private static string CleanName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Link";
        }

        char[] invalidCharacters =
        {
            '\\', '/', ':', '{', '}', '[', ']',
            '|', ';', '<', '>', '?', '`', '~'
        };

        string result = name;

        foreach (char invalidCharacter in invalidCharacters)
        {
            result = result.Replace(
                invalidCharacter.ToString(),
                "_"
            );
        }

        result = result.Trim();

        return string.IsNullOrWhiteSpace(result)
            ? "Link"
            : result;
    }

    private class SelectedLinkedElementInfo
    {
        public string LinkName { get; set; }
        public long ElementId { get; set; }
        public string CategoryName { get; set; }
    }
}