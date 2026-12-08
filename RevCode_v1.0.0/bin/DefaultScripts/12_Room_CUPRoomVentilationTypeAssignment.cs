using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.DB.Architecture;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;

public static class GeneratedCommand
{
    public static string Execute(UIApplication uiApp)
    {
        Document doc = uiApp.ActiveUIDocument.Document;

        string excelFilePath = @"C:\Users\iirwanuddin\OneDrive - Exyte\Documents\Exyte\00_Proposal\07_AST\00_Doc\In\260731_From LK (CUP Roombook for Ventilation Mode)\Broadcom_Room Book_CUP.xlsx";

        StringBuilder report = new StringBuilder();

        int excelRoomRows = 0;
        int matchedCount = 0;
        int updatedCount = 0;
        int unmatchedCount = 0;
        int ambiguousCount = 0;
        int failedUpdateCount = 0;

        Dictionary<string, string> levelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "LEVEL 1", "CUP1 LEVEL 1" },
            { "LEVEL 1 MEZZANINE", "CUP1 LEVEL 1 MEZZANINE" },
            { "LEVEL 2", "CUP1 LEVEL 2" },
            { "LEVEL 3", "CUP1 LEVEL 3" },
            { "LEVEL LR", "CUP1 LEVEL LR" },
            { "LEVEL 4", "CUP1 LEVEL 4" },
            { "LEVEL R1", "CUP1 LEVEL R1" },
            { "LEVEL R2", "CUP1 LEVEL R2" },
            { "LEVEL UR", "CUP1 LEVEL UR" }
        };

        object excelApp = null;
        object workbooks = null;
        object workbook = null;
        object worksheets = null;
        object worksheet = null;
        object usedRange = null;

        try
        {
            if (!System.IO.File.Exists(excelFilePath))
            {
                string missingFileMsg = "Excel file not found:\n" + excelFilePath;
                TaskDialog.Show("Room Update from Excel", missingFileMsg);
                return missingFileMsg;
            }

            List<Room> allRooms = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Rooms)
                .WhereElementIsNotElementType()
                .Cast<Room>()
                .Where(r => r != null)
                .ToList();

            Dictionary<string, List<Room>> roomsByLevel = new Dictionary<string, List<Room>>(StringComparer.OrdinalIgnoreCase);

            foreach (Room room in allRooms)
            {
                string levelName = GetRoomLevelName(doc, room);

                if (string.IsNullOrWhiteSpace(levelName))
                    continue;

                if (!roomsByLevel.ContainsKey(levelName))
                    roomsByLevel[levelName] = new List<Room>();

                roomsByLevel[levelName].Add(room);
            }

            Type excelType = Type.GetTypeFromProgID("Excel.Application");

            if (excelType == null)
            {
                string msg = "Microsoft Excel COM is not available. Please make sure Microsoft Excel is installed on this machine.";
                TaskDialog.Show("Room Update from Excel", msg);
                return msg;
            }

            excelApp = Activator.CreateInstance(excelType);

            excelApp.GetType().InvokeMember(
                "Visible",
                System.Reflection.BindingFlags.SetProperty,
                null,
                excelApp,
                new object[] { false });

            excelApp.GetType().InvokeMember(
                "DisplayAlerts",
                System.Reflection.BindingFlags.SetProperty,
                null,
                excelApp,
                new object[] { false });

            workbooks = excelApp.GetType().InvokeMember(
                "Workbooks",
                System.Reflection.BindingFlags.GetProperty,
                null,
                excelApp,
                null);

            workbook = workbooks.GetType().InvokeMember(
                "Open",
                System.Reflection.BindingFlags.InvokeMethod,
                null,
                workbooks,
                new object[] { excelFilePath });

            worksheets = workbook.GetType().InvokeMember(
                "Worksheets",
                System.Reflection.BindingFlags.GetProperty,
                null,
                workbook,
                null);

            worksheet = worksheets.GetType().InvokeMember(
                "Item",
                System.Reflection.BindingFlags.GetProperty,
                null,
                worksheets,
                new object[] { "MASTER LIST" });

            usedRange = worksheet.GetType().InvokeMember(
                "UsedRange",
                System.Reflection.BindingFlags.GetProperty,
                null,
                worksheet,
                null);

            object valueObj = usedRange.GetType().InvokeMember(
                "Value2",
                System.Reflection.BindingFlags.GetProperty,
                null,
                usedRange,
                null);

            object[,] values = valueObj as object[,];

            if (values == null)
            {
                string msg = "Unable to read Excel data from sheet \"MASTER LIST\". The used range may contain only one cell or invalid data.";
                TaskDialog.Show("Room Update from Excel", msg);
                return msg;
            }

            int rowStart = values.GetLowerBound(0);
            int rowEnd = values.GetUpperBound(0);

            string currentExcelLevel = "";
            string currentRevitLevel = "";

            using (Transaction tx = new Transaction(doc, "Update Room Number and Ventillation from Excel"))
            {
                tx.Start();

                for (int row = rowStart; row <= rowEnd; row++)
                {
                    string colA = GetExcelString(values, row, 1);
                    string colC = GetExcelString(values, row, 3);
                    string colJ = GetExcelString(values, row, 10);

                    if (string.IsNullOrWhiteSpace(colA) && string.IsNullOrWhiteSpace(colC))
                        continue;

                    string possibleLevel = NormalizeLevelText(colA);

                    if (levelMap.ContainsKey(possibleLevel))
                    {
                        currentExcelLevel = possibleLevel;
                        currentRevitLevel = levelMap[possibleLevel];
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(currentExcelLevel) || string.IsNullOrWhiteSpace(currentRevitLevel))
                        continue;

                    string excelRoomId = colA;
                    string excelRoomName = colC;
                    string excelVentMode = colJ;

                    if (string.IsNullOrWhiteSpace(excelRoomName))
                        continue;

                    excelRoomRows++;

                    List<Room> candidates = FindRoomCandidates(roomsByLevel, currentRevitLevel, excelRoomName);

                    if (candidates.Count == 0)
                    {
                        unmatchedCount++;
                        report.AppendLine(
                            "NOT FOUND | Excel Level: " + currentExcelLevel +
                            " | Revit Level: " + currentRevitLevel +
                            " | Room Name: " + excelRoomName +
                            " | Room ID: " + excelRoomId);
                        continue;
                    }

                    if (candidates.Count > 1)
                    {
                        ambiguousCount++;
                        report.AppendLine(
                            "AMBIGUOUS | Excel Level: " + currentExcelLevel +
                            " | Revit Level: " + currentRevitLevel +
                            " | Room Name: " + excelRoomName +
                            " | Room ID: " + excelRoomId +
                            " | Matching Revit rooms found: " + candidates.Count);
                        continue;
                    }

                    Room room = candidates[0];
                    matchedCount++;

                    bool numberOk = SetRoomNumber(room, excelRoomId, out string numberError);

                    bool ventillationOk = SetParameterByName(
                        room,
                        "ex_A_Ventillation",
                        excelVentMode,
                        out string ventillationError);

                    if (numberOk && ventillationOk)
                    {
                        updatedCount++;
                    }
                    else
                    {
                        failedUpdateCount++;
                        report.AppendLine(
                            "FAILED UPDATE | Excel Level: " + currentExcelLevel +
                            " | Revit Level: " + currentRevitLevel +
                            " | Room Name: " + excelRoomName +
                            " | Room ID: " + excelRoomId +
                            " | Number status: " + (numberOk ? "OK" : numberError) +
                            " | ex_A_Ventillation status: " + (ventillationOk ? "OK" : ventillationError));
                    }
                }

                tx.Commit();
            }

            try
            {
                workbook.GetType().InvokeMember(
                    "Close",
                    System.Reflection.BindingFlags.InvokeMethod,
                    null,
                    workbook,
                    new object[] { false });
            }
            catch { }

            try
            {
                excelApp.GetType().InvokeMember(
                    "Quit",
                    System.Reflection.BindingFlags.InvokeMethod,
                    null,
                    excelApp,
                    null);
            }
            catch { }

            StringBuilder output = new StringBuilder();

            output.AppendLine("Room Update from Excel Completed");
            output.AppendLine("");
            output.AppendLine("Excel room rows processed: " + excelRoomRows);
            output.AppendLine("Matched rooms: " + matchedCount);
            output.AppendLine("Successfully updated: " + updatedCount);
            output.AppendLine("Unmatched rooms: " + unmatchedCount);
            output.AppendLine("Ambiguous matches: " + ambiguousCount);
            output.AppendLine("Failed updates: " + failedUpdateCount);

            if (report.Length > 0)
            {
                output.AppendLine("");
                output.AppendLine("Report:");
                output.AppendLine(report.ToString());
            }

            string finalResult = output.ToString();
            TaskDialog.Show("Room Update from Excel", finalResult);
            return finalResult;
        }
        catch (Exception ex)
        {
            string error = "Error: " + ex.Message + "\n\n" + ex.StackTrace;
            TaskDialog.Show("Room Update from Excel Error", error);
            return error;
        }
        finally
        {
            ReleaseComObject(usedRange);
            ReleaseComObject(worksheet);
            ReleaseComObject(worksheets);
            ReleaseComObject(workbook);
            ReleaseComObject(workbooks);

            if (excelApp != null)
            {
                try
                {
                    excelApp.GetType().InvokeMember(
                        "Quit",
                        System.Reflection.BindingFlags.InvokeMethod,
                        null,
                        excelApp,
                        null);
                }
                catch { }
            }

            ReleaseComObject(excelApp);
        }
    }

    private static string GetExcelString(object[,] values, int row, int col)
    {
        try
        {
            object value = values[row, col];

            if (value == null)
                return "";

            return value.ToString().Trim();
        }
        catch
        {
            return "";
        }
    }

    private static string NormalizeLevelText(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";

        string result = value.Trim().ToUpperInvariant();

        while (result.Contains("  "))
            result = result.Replace("  ", " ");

        return result;
    }

    private static string NormalizeRoomName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";

        string result = value.Trim().ToUpperInvariant();

        while (result.Contains("  "))
            result = result.Replace("  ", " ");

        return result;
    }

    private static string GetRoomLevelName(Document doc, Room room)
    {
        try
        {
            if (room.LevelId != ElementId.InvalidElementId)
            {
                Level level = doc.GetElement(room.LevelId) as Level;

                if (level != null)
                    return level.Name;
            }

            Parameter levelParam = room.get_Parameter(BuiltInParameter.ROOM_LEVEL_ID);

            if (levelParam != null && levelParam.StorageType == StorageType.ElementId)
            {
                Level level = doc.GetElement(levelParam.AsElementId()) as Level;

                if (level != null)
                    return level.Name;
            }
        }
        catch { }

        return "";
    }

    private static List<Room> FindRoomCandidates(
        Dictionary<string, List<Room>> roomsByLevel,
        string revitLevelName,
        string excelRoomName)
    {
        List<Room> result = new List<Room>();

        if (!roomsByLevel.ContainsKey(revitLevelName))
            return result;

        string targetName = NormalizeRoomName(excelRoomName);

        result = roomsByLevel[revitLevelName]
            .Where(r => NormalizeRoomName(r.Name) == targetName)
            .ToList();

        if (result.Count > 0)
            return result;

        List<Room> softMatches = roomsByLevel[revitLevelName]
            .Where(r =>
            {
                string revitRoomName = NormalizeRoomName(r.Name);

                if (string.IsNullOrWhiteSpace(revitRoomName))
                    return false;

                return revitRoomName.Contains(targetName) || targetName.Contains(revitRoomName);
            })
            .ToList();

        return softMatches;
    }

    private static bool SetRoomNumber(Room room, string value, out string error)
    {
        error = "";

        try
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                error = "Excel Room ID is blank.";
                return false;
            }

            Parameter numberParam = room.get_Parameter(BuiltInParameter.ROOM_NUMBER);

            if (numberParam == null)
            {
                error = "Room Number parameter not found.";
                return false;
            }

            if (numberParam.IsReadOnly)
            {
                error = "Room Number parameter is read-only.";
                return false;
            }

            numberParam.Set(value.Trim());
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool SetParameterByName(Element element, string paramName, string value, out string error)
    {
        error = "";

        try
        {
            Parameter param = element.LookupParameter(paramName);

            if (param == null)
            {
                error = "Parameter not found: " + paramName;
                return false;
            }

            if (param.IsReadOnly)
            {
                error = "Parameter is read-only: " + paramName;
                return false;
            }

            string safeValue = value == null ? "" : value.Trim();

            if (param.StorageType == StorageType.String)
            {
                param.Set(safeValue);
                return true;
            }

            if (param.StorageType == StorageType.Integer)
            {
                int intValue;

                if (int.TryParse(safeValue, out intValue))
                {
                    param.Set(intValue);
                    return true;
                }

                error = "Value is not a valid integer: " + safeValue;
                return false;
            }

            if (param.StorageType == StorageType.Double)
            {
                double doubleValue;

                if (double.TryParse(safeValue, out doubleValue))
                {
                    param.Set(doubleValue);
                    return true;
                }

                error = "Value is not a valid number: " + safeValue;
                return false;
            }

            if (param.StorageType == StorageType.ElementId)
            {
                error = "ElementId parameter cannot be set from Excel text.";
                return false;
            }

            error = "Unsupported parameter type.";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static void ReleaseComObject(object obj)
    {
        try
        {
            if (obj != null && Marshal.IsComObject(obj))
                Marshal.ReleaseComObject(obj);
        }
        catch { }
    }
}