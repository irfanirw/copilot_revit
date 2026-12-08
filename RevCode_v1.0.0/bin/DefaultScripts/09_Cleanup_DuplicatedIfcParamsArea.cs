using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Globalization;

public static class GeneratedCommand
{
    public static string Execute(UIApplication uiApp)
    {
        Document doc = uiApp.ActiveUIDocument.Document;

        const string dialogTitle =
            "Remove Duplicate IFC Area Parameters";

        try
        {
            Category areaCategory = Category.GetCategory(
                doc,
                BuiltInCategory.OST_Areas);

            if (areaCategory == null)
            {
                string message =
                    "The Areas category could not be found.";

                TaskDialog.Show(dialogTitle, message);
                return message;
            }

            List<ParameterBindingInfo> areaIfcParameters =
                CollectAreaIfcParameters(
                    doc,
                    areaCategory.Id);

            if (areaIfcParameters.Count == 0)
            {
                string message =
                    "No project parameters bound to the Areas category " +
                    "were found under the IFC parameter group.";

                TaskDialog.Show(dialogTitle, message);
                return message;
            }

            /*
             * Normalize each name before grouping.
             *
             * Examples treated as duplicates:
             * - Beam Façade
             * - BeamFacade
             * - beam-facade
             * - BEAM_FAÇADE
             */
            List<IGrouping<string, ParameterBindingInfo>>
                duplicateGroups = areaIfcParameters
                    .GroupBy(
                        item => NormalizeParameterName(
                            item.Definition.Name),
                        StringComparer.OrdinalIgnoreCase)
                    .Where(group =>
                        !string.IsNullOrWhiteSpace(group.Key) &&
                        group.Count() > 1)
                    .OrderBy(group =>
                        group.First().Definition.Name)
                    .ToList();

            if (duplicateGroups.Count == 0)
            {
                string message =
                    "No duplicated project-parameter names were found " +
                    "under the IFC parameter group for the Areas category.";

                TaskDialog.Show(dialogTitle, message);
                return message;
            }

            /*
             * Collect Area instances once and reuse the collection
             * when checking every parameter definition.
             */
            List<Element> areaInstances =
                new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_Areas)
                    .WhereElementIsNotElementType()
                    .ToElements()
                    .ToList();

            /*
             * Although Areas normally use instance parameters,
             * this collection supports any unusual type binding.
             */
            List<Element> areaTypes =
                new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_Areas)
                    .WhereElementIsElementType()
                    .ToElements()
                    .ToList();

            List<ParameterBindingInfo> parametersToRemove =
                new List<ParameterBindingInfo>();

            StringBuilder analysisReport =
                new StringBuilder();

            foreach (
                IGrouping<string, ParameterBindingInfo> duplicateGroup
                in duplicateGroups)
            {
                List<ParameterBindingInfo> groupParameters =
                    duplicateGroup.ToList();

                foreach (ParameterBindingInfo parameterInfo
                    in groupParameters)
                {
                    parameterInfo.HasAnyValue =
                        HasAnyAreaValue(
                            parameterInfo.Definition,
                            parameterInfo.Binding,
                            areaInstances,
                            areaTypes);
                }

                List<ParameterBindingInfo> parametersWithValues =
                    groupParameters
                        .Where(item => item.HasAnyValue)
                        .ToList();

                List<ParameterBindingInfo> emptyParameters =
                    groupParameters
                        .Where(item => !item.HasAnyValue)
                        .ToList();

                string displayedNames = string.Join(
                    ", ",
                    groupParameters
                        .Select(item =>
                            "\"" + item.Definition.Name + "\"")
                        .Distinct()
                        .OrderBy(name => name));

                if (emptyParameters.Count == 0)
                {
                    analysisReport.AppendLine(
                        displayedNames +
                        ": no parameters removed because every " +
                        "definition contains a value.");

                    continue;
                }

                if (parametersWithValues.Count > 0)
                {
                    /*
                     * At least one duplicate contains a value.
                     * Keep every definition containing data and
                     * remove only the empty definitions.
                     */
                    parametersToRemove.AddRange(
                        emptyParameters);

                    analysisReport.AppendLine(
                        displayedNames +
                        ": marked " +
                        emptyParameters.Count +
                        " empty definition(s) for removal and kept " +
                        parametersWithValues.Count +
                        " definition(s) containing values.");
                }
                else
                {
                    /*
                     * All duplicated definitions are empty.
                     *
                     * Keep one definition and remove the rest.
                     * Prefer the definition having:
                     *
                     * 1. The most exact and readable name
                     * 2. The lowest internal definition ID
                     */
                    ParameterBindingInfo parameterToKeep =
                        emptyParameters
                            .OrderByDescending(item =>
                                GetReadableNameScore(
                                    item.Definition.Name))
                            .ThenBy(item =>
                                GetDefinitionSortId(
                                    item.Definition))
                            .First();

                    List<ParameterBindingInfo> duplicatesToRemove =
                        emptyParameters
                            .Where(item =>
                                !ReferenceEquals(
                                    item,
                                    parameterToKeep))
                            .ToList();

                    parametersToRemove.AddRange(
                        duplicatesToRemove);

                    analysisReport.AppendLine(
                        displayedNames +
                        ": all " +
                        emptyParameters.Count +
                        " definitions are empty. Kept \"" +
                        parameterToKeep.Definition.Name +
                        "\" and marked " +
                        duplicatesToRemove.Count +
                        " definition(s) for removal.");
                }
            }

            /*
             * Prevent a definition from being processed more
             * than once.
             */
            parametersToRemove = parametersToRemove
                .GroupBy(item =>
                    GetDefinitionIdentity(
                        item.Definition))
                .Select(group => group.First())
                .ToList();

            if (parametersToRemove.Count == 0)
            {
                string message =
                    "Duplicated IFC Area parameters were found, but " +
                    "no definitions qualified for removal.\n\n" +
                    "Analysis:\n" +
                    analysisReport.ToString();

                TaskDialog.Show(dialogTitle, message);
                return message;
            }

            int removedCount = 0;

            List<string> removedParameters =
                new List<string>();

            List<string> failedParameters =
                new List<string>();

            using (Transaction transaction = new Transaction(
                doc,
                "Remove Empty Duplicate IFC Area Parameters"))
            {
                transaction.Start();

                try
                {
                    foreach (
                        ParameterBindingInfo parameterInfo
                        in parametersToRemove)
                    {
                        string description =
                            GetParameterDescription(
                                parameterInfo.Definition,
                                parameterInfo.Binding);

                        bool removed =
                            doc.ParameterBindings.Remove(
                                parameterInfo.Definition);

                        if (removed)
                        {
                            removedCount++;
                            removedParameters.Add(description);
                        }
                        else
                        {
                            failedParameters.Add(description);
                        }
                    }

                    transaction.Commit();
                }
                catch
                {
                    if (transaction.GetStatus() ==
                        TransactionStatus.Started)
                    {
                        transaction.RollBack();
                    }

                    throw;
                }
            }

            StringBuilder result =
                new StringBuilder();

            result.AppendLine(
                "IFC Area parameter cleanup completed.");

            result.AppendLine();

            result.AppendLine(
                "Duplicate name groups found: " +
                duplicateGroups.Count);

            result.AppendLine(
                "Parameter definitions removed: " +
                removedCount);

            result.AppendLine(
                "Parameter definitions not removed: " +
                failedParameters.Count);

            if (removedParameters.Count > 0)
            {
                result.AppendLine();
                result.AppendLine("Removed definitions:");

                foreach (string parameter
                    in removedParameters.OrderBy(name => name))
                {
                    result.AppendLine("- " + parameter);
                }
            }

            if (failedParameters.Count > 0)
            {
                result.AppendLine();
                result.AppendLine(
                    "Definitions that could not be removed:");

                foreach (string parameter
                    in failedParameters.OrderBy(name => name))
                {
                    result.AppendLine("- " + parameter);
                }
            }

            result.AppendLine();
            result.AppendLine("Analysis:");
            result.Append(analysisReport);

            string output = result.ToString();

            TaskDialog.Show(dialogTitle, output);
            return output;
        }
        catch (Exception exception)
        {
            string errorMessage =
                "The IFC Area parameter cleanup could not be completed." +
                "\n\n" +
                exception.GetType().Name +
                ": " +
                exception.Message;

            TaskDialog.Show(
                dialogTitle,
                errorMessage);

            return errorMessage;
        }
    }

    private static List<ParameterBindingInfo>
        CollectAreaIfcParameters(
            Document doc,
            ElementId areaCategoryId)
    {
        List<ParameterBindingInfo> parameters =
            new List<ParameterBindingInfo>();

        BindingMap bindingMap =
            doc.ParameterBindings;

        DefinitionBindingMapIterator iterator =
            bindingMap.ForwardIterator();

        iterator.Reset();

        while (iterator.MoveNext())
        {
            Definition definition =
                iterator.Key as Definition;

            Binding binding =
                iterator.Current as Binding;

            if (definition == null ||
                binding == null)
            {
                continue;
            }

            ElementBinding elementBinding =
                binding as ElementBinding;

            if (elementBinding == null ||
                elementBinding.Categories == null)
            {
                continue;
            }

            bool isBoundToAreas =
                elementBinding.Categories
                    .Cast<Category>()
                    .Any(category =>
                        category != null &&
                        category.Id.Value ==
                        areaCategoryId.Value);

            if (!isBoundToAreas)
                continue;

            if (!IsIfcParameterGroup(definition))
                continue;

            parameters.Add(
                new ParameterBindingInfo
                {
                    Definition = definition,
                    Binding = binding,
                    HasAnyValue = false
                });
        }

        return parameters;
    }

    private static bool IsIfcParameterGroup(
        Definition definition)
    {
        if (definition == null)
            return false;

        try
        {
            ForgeTypeId groupTypeId =
                definition.GetGroupTypeId();

            if (groupTypeId == null)
                return false;

            string typeId =
                groupTypeId.TypeId ?? string.Empty;

            /*
             * This check is independent of the Revit
             * interface language.
             */
            if (typeId.IndexOf(
                    "ifc",
                    StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            string groupLabel =
                LabelUtils.GetLabelForGroup(
                    groupTypeId);

            return string.Equals(
                       groupLabel,
                       "IFC",
                       StringComparison.OrdinalIgnoreCase)
                   ||
                   string.Equals(
                       groupLabel,
                       "IFC Parameters",
                       StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string NormalizeParameterName(
        string parameterName)
    {
        if (string.IsNullOrWhiteSpace(parameterName))
            return string.Empty;

        /*
         * FormD separates letters from diacritic marks.
         *
         * Example:
         * "Façade" becomes characters equivalent to
         * "Facade" plus a removable diacritic mark.
         */
        string decomposedName =
            parameterName.Normalize(
                NormalizationForm.FormD);

        StringBuilder normalizedName =
            new StringBuilder();

        foreach (char character in decomposedName)
        {
            UnicodeCategory category =
                CharUnicodeInfo.GetUnicodeCategory(
                    character);

            /*
             * Remove accent and diacritic marks.
             */
            if (category ==
                    UnicodeCategory.NonSpacingMark ||
                category ==
                    UnicodeCategory.SpacingCombiningMark ||
                category ==
                    UnicodeCategory.EnclosingMark)
            {
                continue;
            }

            /*
             * Keep only letters and digits.
             *
             * Spaces, hyphens, underscores, brackets and other
             * punctuation are ignored.
             */
            if (char.IsLetterOrDigit(character))
            {
                normalizedName.Append(
                    char.ToUpperInvariant(character));
            }
        }

        return normalizedName
            .ToString()
            .Normalize(NormalizationForm.FormC);
    }

    private static bool HasAnyAreaValue(
        Definition definition,
        Binding binding,
        IList<Element> areaInstances,
        IList<Element> areaTypes)
    {
        IEnumerable<Element> elementsToCheck;

        if (binding is TypeBinding)
        {
            elementsToCheck = areaTypes;
        }
        else
        {
            elementsToCheck = areaInstances;
        }

        foreach (Element element in elementsToCheck)
        {
            Parameter parameter =
                FindMatchingParameter(
                    element,
                    definition);

            if (parameter == null)
                continue;

            if (ParameterContainsMeaningfulValue(
                parameter))
            {
                return true;
            }
        }

        return false;
    }

    private static Parameter FindMatchingParameter(
        Element element,
        Definition definition)
    {
        if (element == null ||
            definition == null)
        {
            return null;
        }

        /*
         * Project parameters obtained from ParameterBindings
         * normally use InternalDefinition.
         *
         * Compare Parameter.Id with InternalDefinition.Id.
         * Do not call get_Parameter(ElementId), because Revit
         * does not provide that overload.
         */
        InternalDefinition internalDefinition =
            definition as InternalDefinition;

        if (internalDefinition != null)
        {
            long definitionId =
                internalDefinition.Id.Value;

            foreach (Parameter parameter
                in element.Parameters)
            {
                if (parameter == null)
                    continue;

                if (parameter.Id.Value == definitionId)
                    return parameter;
            }
        }

        ExternalDefinition externalDefinition =
            definition as ExternalDefinition;

        if (externalDefinition != null)
        {
            Parameter parameterByGuid =
                element.get_Parameter(
                    externalDefinition.GUID);

            if (parameterByGuid != null)
                return parameterByGuid;
        }

        /*
         * LookupParameter is intentionally not used because
         * several parameters may have equivalent names.
         */
        return null;
    }

    private static bool ParameterContainsMeaningfulValue(
        Parameter parameter)
    {
        if (parameter == null ||
            !parameter.HasValue)
        {
            return false;
        }

        switch (parameter.StorageType)
        {
            case StorageType.String:
                return !string.IsNullOrWhiteSpace(
                    parameter.AsString());

            case StorageType.Integer:
                /*
                 * Zero is still considered an assigned value
                 * when HasValue is true.
                 */
                return true;

            case StorageType.Double:
                /*
                 * Zero is still considered an assigned value
                 * when HasValue is true.
                 */
                return true;

            case StorageType.ElementId:
                ElementId valueId =
                    parameter.AsElementId();

                return valueId != null &&
                       valueId != ElementId.InvalidElementId;

            default:
                return false;
        }
    }

    private static int GetReadableNameScore(
        string parameterName)
    {
        if (string.IsNullOrWhiteSpace(parameterName))
            return 0;

        int score = 0;

        /*
         * Prefer a readable name containing word separators.
         * For example, prefer "Beam Façade" over "BeamFacade".
         */
        if (parameterName.Any(char.IsWhiteSpace))
            score += 100;

        /*
         * Prefer names retaining meaningful diacritics.
         */
        string withoutDiacritics =
            RemoveDiacritics(parameterName);

        if (!string.Equals(
                parameterName,
                withoutDiacritics,
                StringComparison.Ordinal))
        {
            score += 20;
        }

        /*
         * Prefer conventional title-style capitalization.
         */
        if (parameterName.Any(char.IsUpper) &&
            parameterName.Any(char.IsLower))
        {
            score += 10;
        }

        return score;
    }

    private static string RemoveDiacritics(
        string value)
    {
        if (string.IsNullOrEmpty(value))
            return value;

        string decomposed =
            value.Normalize(
                NormalizationForm.FormD);

        StringBuilder result =
            new StringBuilder();

        foreach (char character in decomposed)
        {
            UnicodeCategory category =
                CharUnicodeInfo.GetUnicodeCategory(
                    character);

            if (category !=
                    UnicodeCategory.NonSpacingMark &&
                category !=
                    UnicodeCategory.SpacingCombiningMark &&
                category !=
                    UnicodeCategory.EnclosingMark)
            {
                result.Append(character);
            }
        }

        return result
            .ToString()
            .Normalize(NormalizationForm.FormC);
    }

    private static string GetDefinitionIdentity(
        Definition definition)
    {
        ExternalDefinition externalDefinition =
            definition as ExternalDefinition;

        if (externalDefinition != null)
        {
            return "GUID:" +
                   externalDefinition.GUID.ToString();
        }

        InternalDefinition internalDefinition =
            definition as InternalDefinition;

        if (internalDefinition != null)
        {
            return "ID:" +
                   internalDefinition.Id.Value.ToString();
        }

        return "OBJECT:" +
               definition.GetHashCode().ToString();
    }

    private static long GetDefinitionSortId(
        Definition definition)
    {
        InternalDefinition internalDefinition =
            definition as InternalDefinition;

        if (internalDefinition != null)
        {
            return internalDefinition.Id.Value;
        }

        return long.MaxValue;
    }

    private static string GetParameterDescription(
        Definition definition,
        Binding binding)
    {
        string bindingType =
            binding is TypeBinding
                ? "Type"
                : "Instance";

        InternalDefinition internalDefinition =
            definition as InternalDefinition;

        if (internalDefinition != null)
        {
            return definition.Name +
                   " [ID: " +
                   internalDefinition.Id.Value +
                   "; Binding: " +
                   bindingType +
                   "]";
        }

        ExternalDefinition externalDefinition =
            definition as ExternalDefinition;

        if (externalDefinition != null)
        {
            return definition.Name +
                   " [GUID: " +
                   externalDefinition.GUID +
                   "; Binding: " +
                   bindingType +
                   "]";
        }

        return definition.Name +
               " [Binding: " +
               bindingType +
               "]";
    }

    private class ParameterBindingInfo
    {
        public Definition Definition { get; set; }

        public Binding Binding { get; set; }

        public bool HasAnyValue { get; set; }
    }
}