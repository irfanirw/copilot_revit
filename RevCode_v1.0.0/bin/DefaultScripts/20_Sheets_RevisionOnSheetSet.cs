using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Linq;
using System.Collections.Generic;
using WF = System.Windows.Forms;
using SD = System.Drawing;
using RevitDialog = Autodesk.Revit.UI.TaskDialog;

public static class GeneratedCommand
{
    public static string Execute(UIApplication uiApp)
    {
        Document doc = uiApp.ActiveUIDocument.Document;
        var sets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheetSet))
            .Cast<ViewSheetSet>().OrderBy(s => s.Name).ToList();
        if (sets.Count == 0) return Show("No saved sheet sets found.");

        ViewSheetSet set;
        using (var form = Window("Select Sheet Set", 500, 140))
        {
            var label = new WF.Label { Text = "Choose a saved sheet set:", AutoSize = true, Left = 16, Top = 16 };
            var list = new WF.ComboBox { Left = 16, Top = 42, Width = 468,
                DropDownStyle = WF.ComboBoxStyle.DropDownList };
            foreach (var item in sets) list.Items.Add(item.Name);
            list.SelectedIndex = 0;
            form.Controls.AddRange(new WF.Control[] { label, list });
            AddButtons(form);
            if (form.ShowDialog() != WF.DialogResult.OK) return "Cancelled.";
            set = sets[list.SelectedIndex];
        }

        var sheets = set.Views.Cast<Autodesk.Revit.DB.View>().OfType<ViewSheet>()
            .GroupBy(s => s.Id).Select(g => g.First()).ToList();
        if (sheets.Count == 0) return Show("The selected set contains no sheets.");
        var revisions = new FilteredElementCollector(doc).OfClass(typeof(Revision))
            .Cast<Revision>().OrderBy(r => r.SequenceNumber).ToList();
        if (revisions.Count == 0) return Show("No project revisions found.");

        var selected = new List<ElementId>();
        using (var form = Window("Select Revisions", 860, 500))
        {
            form.FormBorderStyle = WF.FormBorderStyle.Sizable;
            form.MinimumSize = new SD.Size(660, 350);
            var label = new WF.Label { Text = set.Name + " | " + sheets.Count + " sheets. Check the revisions to add.",
                Left = 16, Top = 16, Width = 828, AutoEllipsis = true,
                Anchor = WF.AnchorStyles.Top | WF.AnchorStyles.Left | WF.AnchorStyles.Right };
            var grid = new WF.DataGridView { Left = 16, Top = 46, Width = 828, Height = 390,
                Anchor = WF.AnchorStyles.Top | WF.AnchorStyles.Bottom | WF.AnchorStyles.Left | WF.AnchorStyles.Right,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersVisible = false, BackgroundColor = SD.Color.White };
            grid.RowTemplate.Height = 27;
            grid.AlternatingRowsDefaultCellStyle.BackColor = SD.Color.AliceBlue;
            grid.Columns.Add(new WF.DataGridViewCheckBoxColumn { HeaderText = "Apply", Width = 60,
                SortMode = WF.DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(TextColumn("Sequence", 85));
            var description = TextColumn("Revision Description", 400);
            description.AutoSizeMode = WF.DataGridViewAutoSizeColumnMode.Fill;
            grid.Columns.Add(description);
            grid.Columns.Add(TextColumn("Revision Date", 145));
            foreach (var revision in revisions)
            {
                int row = grid.Rows.Add(false, revision.SequenceNumber, revision.Description, revision.RevisionDate);
                grid.Rows[row].Tag = revision.Id;
            }
            grid.CurrentCellDirtyStateChanged += (sender, args) =>
            {
                if (grid.IsCurrentCellDirty) grid.CommitEdit(WF.DataGridViewDataErrorContexts.Commit);
            };
            form.Controls.AddRange(new WF.Control[] { label, grid });
            var ok = AddButtons(form);
            ok.Enabled = false;
            grid.CellValueChanged += (sender, args) =>
                ok.Enabled = grid.Rows.Cast<WF.DataGridViewRow>().Any(r => object.Equals(r.Cells[0].Value, true));
            if (form.ShowDialog() != WF.DialogResult.OK) return "Cancelled.";
            foreach (WF.DataGridViewRow row in grid.Rows)
                if (object.Equals(row.Cells[0].Value, true)) selected.Add((ElementId)row.Tag);
        }

        int updated = 0;
        try
        {
            using (var tx = new Transaction(doc, "Apply Revisions to Sheet Set"))
            {
                if (tx.Start() != TransactionStatus.Started) return Show("Could not start the transaction.");
                foreach (var sheet in sheets)
                {
                    var ids = new HashSet<ElementId>(sheet.GetAdditionalRevisionIds());
                    int before = ids.Count;
                    ids.UnionWith(selected);
                    if (ids.Count == before) continue;
                    sheet.SetAdditionalRevisionIds(ids.ToList());
                    updated++;
                }
                var status = tx.Commit();
                if (status != TransactionStatus.Committed)
                    return Show("Revision assignment was not confirmed. Transaction status: " + status);
            }
        }
        catch (Exception ex) { return Show("Revision assignment failed: " + ex.Message); }
        return Show("Sheet set: " + set.Name + "\nRevisions selected: " + selected.Count +
            "\nSheets updated: " + updated + "\nSheets unchanged: " + (sheets.Count - updated));
    }

    private static WF.Form Window(string title, int width, int height)
    {
        return new WF.Form { Text = title, ClientSize = new SD.Size(width, height),
            StartPosition = WF.FormStartPosition.CenterScreen, FormBorderStyle = WF.FormBorderStyle.FixedDialog };
    }

    private static WF.Button AddButtons(WF.Form form)
    {
        var anchor = WF.AnchorStyles.Bottom | WF.AnchorStyles.Right;
        var ok = new WF.Button { Text = "OK", Width = 90, Height = 30, Anchor = anchor,
            Left = form.ClientSize.Width - 106, Top = form.ClientSize.Height - 46, DialogResult = WF.DialogResult.OK };
        var cancel = new WF.Button { Text = "Cancel", Width = 90, Height = 30, Anchor = anchor,
            Left = ok.Left - 100, Top = ok.Top, DialogResult = WF.DialogResult.Cancel };
        form.Controls.AddRange(new WF.Control[] { ok, cancel });
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return ok;
    }

    private static WF.DataGridViewTextBoxColumn TextColumn(string title, int width)
    {
        return new WF.DataGridViewTextBoxColumn { HeaderText = title, Width = width, ReadOnly = true,
            SortMode = WF.DataGridViewColumnSortMode.NotSortable };
    }

    private static string Show(string message)
    {
        RevitDialog.Show("Revision Assignment", message);
        return message;
    }
}
// END OF SCRIPT