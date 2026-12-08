using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using WF = System.Windows.Forms;
using SD = System.Drawing;

public static class GeneratedCommand
{
    private sealed class RevitWindow : WF.IWin32Window
    {
        public IntPtr Handle { get; private set; }

        public RevitWindow(IntPtr handle)
        {
            Handle = handle;
        }
    }

    private sealed class LinkRow
    {
        public string Name;
        public List<RevitLinkInstance> Instances;
        public List<LinkRow> Children = new List<LinkRow>();
        public bool IsGroup;
        public bool Expanded;
    }

    private sealed class PendingEdit
    {
        public bool? Visible;
        public bool? Halftone;
        public RevitLinkGraphicsSettings Display;

        public bool HasChanges
        {
            get { return Visible.HasValue || Halftone.HasValue || Display != null; }
        }
    }

    private sealed class CurrentState
    {
        public bool?[] Visibility;
        public bool?[] Halftone;
        public string[] Display;
    }

    private sealed class ViewChoice
    {
        public View View;
        public string Label;
        public Dictionary<ElementId, RevitLinkGraphicsSettings> Settings;

        public override string ToString()
        {
            return Label;
        }
    }

    public static string Execute(UIApplication uiApp)
    {
        string result;

        try
        {
            result = Run(uiApp);
        }
        catch (Exception ex)
        {
            result = "Command stopped.\n\n" + ex.Message;
        }

        TaskDialog.Show("Batch Revit Links", result);
        return result;
    }

    private static string Run(UIApplication uiApp)
    {
        UIDocument uidoc = uiApp.ActiveUIDocument;
        if (uidoc == null)
            return "Open a Revit project first.";

        Document doc = uidoc.Document;
        if (doc.IsFamilyDocument || doc.IsReadOnly || doc.IsModifiable)
            return "Run in an editable Revit project with no open transaction.";

        var owner = new RevitWindow(uiApp.MainWindowHandle);
        var sourceViews = GraphicsViews(doc);
        var editableViews = sourceViews.Where(v => !TemplateControlsLinks(doc, v)).ToList();

        if (editableViews.Count == 0)
            return "No eligible host views were found. Template-controlled views are excluded.";

        var selectedIds = new HashSet<ElementId>(uidoc.Selection.GetElementIds());
        var targets = PickViews(
            owner,
            editableViews,
            selectedIds,
            uidoc.ActiveView.Id,
            sourceViews.Count - editableViews.Count);

        if (targets == null)
            return "Cancelled. No changes were made.";

        var links = new FilteredElementCollector(doc)
            .OfClass(typeof(RevitLinkInstance))
            .Cast<RevitLinkInstance>()
            .ToList();

        if (links.Count == 0)
            return "No placed Revit link instances were found.";

        var groups = links.GroupBy(l => l.GetTypeId())
            .Select(g =>
            {
                var instances = g.OrderBy(l => l.Id.Value).ToList();
                Element type = doc.GetElement(g.Key);

                var row = new LinkRow
                {
                    Name = (type == null ? instances[0].Name : type.Name)
                        + (instances.All(l => l.GetLinkDocument() == null) ? " (unloaded)" : ""),
                    Instances = instances,
                    IsGroup = true
                };

                foreach (var link in instances)
                {
                    row.Children.Add(new LinkRow
                    {
                        Name = "    Instance " + link.Id.Value,
                        Instances = new List<RevitLinkInstance> { link }
                    });
                }

                return row;
            })
            .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return ShowLinkWindow(owner, doc, targets, sourceViews, links, groups);
    }

    private static string ShowLinkWindow(
        WF.IWin32Window owner,
        Document doc,
        List<View> targets,
        List<View> sourceViews,
        List<RevitLinkInstance> links,
        List<LinkRow> groups)
    {
        var pending = links.ToDictionary(l => l.Id, l => new PendingEdit());
        var current = ReadStates(targets, links);
        int batches = 0;
        bool accepted = false;

        string viewLabel = targets.Count == 1
            ? targets[0].ViewType + ": " + targets[0].Name
            : targets.Count + " selected views";

        using (var form = MakeForm("Visibility/Graphic Overrides for " + viewLabel, 800, 620))
        {
            var tabs = new WF.TabControl { Dock = WF.DockStyle.Fill };
            var tab = new WF.TabPage("Revit Links");
            tabs.TabPages.Add(tab);

            var grid = new WF.DataGridView
            {
                Dock = WF.DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AllowUserToResizeColumns = false,
                RowHeadersVisible = false,
                MultiSelect = true,
                SelectionMode = WF.DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = SD.SystemColors.Window,
                GridColor = SD.SystemColors.ControlDark,
                BorderStyle = WF.BorderStyle.FixedSingle,
                CellBorderStyle = WF.DataGridViewCellBorderStyle.Single,
                ColumnHeadersHeight = 32,
                ColumnHeadersHeightSizeMode =
                    WF.DataGridViewColumnHeadersHeightSizeMode.DisableResizing
            };
            grid.RowTemplate.Height = 21;

            var expand = TextColumn("", 25);
            expand.DefaultCellStyle.Alignment = WF.DataGridViewContentAlignment.MiddleCenter;
            grid.Columns.Add(expand);
            grid.Columns.Add(CheckColumn("", 29));

            var names = TextColumn("", 250);
            names.AutoSizeMode = WF.DataGridViewAutoSizeColumnMode.Fill;
            names.MinimumWidth = 160;
            grid.Columns.Add(names);

            grid.Columns.Add(CheckColumn("Halftone", 82));

            var underlay = TextColumn("Underlay", 82);
            underlay.DefaultCellStyle.Alignment = WF.DataGridViewContentAlignment.MiddleCenter;
            underlay.DefaultCellStyle.ForeColor = SD.SystemColors.GrayText;
            grid.Columns.Add(underlay);

            grid.Columns.Add(new WF.DataGridViewButtonColumn
            {
                HeaderText = "Display Settings",
                Width = 155,
                SortMode = WF.DataGridViewColumnSortMode.NotSortable
            });

            // Draw one Visibility heading over the expand, checkbox and name cells.
            grid.Paint += (sender, args) =>
            {
                var left = grid.GetCellDisplayRectangle(0, -1, true);
                var right = grid.GetCellDisplayRectangle(2, -1, true);
                var box = SD.Rectangle.Union(left, right);
                if (box.Width < 30 || box.Height < 3)
                    return;

                box.Width--;
                box.Height--;
                args.Graphics.FillRectangle(SD.SystemBrushes.Control, box);
                args.Graphics.DrawRectangle(SD.SystemPens.ControlDark, box);
                WF.TextRenderer.DrawText(
                    args.Graphics, "Visibility", grid.Font, box,
                    SD.SystemColors.ControlText,
                    WF.TextFormatFlags.HorizontalCenter | WF.TextFormatFlags.VerticalCenter);
            };

            var selectAll = Button("Select All");
            var selectNone = Button("Select None");
            var invert = Button("Invert Selection");
            var ok = Button("OK");
            var cancel = Button("Cancel");
            var apply = Button("Apply");
            var help = Button("Help");
            var status = new WF.Label
            {
                AutoSize = true,
                Padding = new WF.Padding(5, 6, 0, 0)
            };

            Func<LinkRow, bool, WF.CheckState> getCheck = (row, visibility) =>
            {
                var values = row.Instances.SelectMany(link =>
                {
                    PendingEdit p = pending[link.Id];
                    bool? change = visibility ? p.Visible : p.Halftone;

                    if (change.HasValue)
                        return new bool?[] { change.Value };

                    CurrentState state = current[link.Id];
                    return visibility ? state.Visibility : state.Halftone;
                }).Distinct().Take(2).ToList();

                if (values.Count != 1 || !values[0].HasValue)
                    return WF.CheckState.Indeterminate;

                return values[0].Value ? WF.CheckState.Checked : WF.CheckState.Unchecked;
            };

            Action refreshGrid = () =>
            {
                foreach (WF.DataGridViewRow gridRow in grid.Rows)
                {
                    var row = (LinkRow)gridRow.Tag;
                    gridRow.Cells[1].Value = getCheck(row, true);
                    gridRow.Cells[3].Value = getCheck(row, false);

                    var labels = row.Instances.SelectMany(link =>
                    {
                        var display = pending[link.Id].Display;
                        return display == null
                            ? current[link.Id].Display
                            : new[] { DisplayName(display) };
                    }).Distinct().Take(2).ToList();

                    gridRow.Cells[5].Value = labels.Count == 1 ? labels[0] : "Mixed";
                }

                int count = pending.Values.Count(p => p.HasChanges);
                apply.Enabled = count > 0;
                status.Text = targets.Count + " view(s) | " + count + " pending";
            };

            Action rebuildGrid = () =>
            {
                int firstVisible = grid.FirstDisplayedScrollingRowIndex;
                var selection = new HashSet<LinkRow>(
                    grid.SelectedRows.Cast<WF.DataGridViewRow>()
                        .Select(r => (LinkRow)r.Tag));

                grid.Rows.Clear();

                foreach (LinkRow group in groups)
                {
                    AddGridRow(grid, group);
                    if (group.Expanded)
                        foreach (LinkRow child in group.Children)
                            AddGridRow(grid, child);
                }

                grid.ClearSelection();
                foreach (WF.DataGridViewRow row in grid.Rows)
                    if (selection.Contains((LinkRow)row.Tag))
                        row.Selected = true;

                if (firstVisible >= 0 && grid.Rows.Count > 0)
                    grid.FirstDisplayedScrollingRowIndex =
                        Math.Min(firstVisible, grid.Rows.Count - 1);

                refreshGrid();
            };

            Action<IEnumerable<LinkRow>, bool, bool> stageCheck = (rows, visibility, value) =>
            {
                foreach (ElementId id in rows.SelectMany(r => r.Instances)
                                             .Select(l => l.Id).Distinct())
                {
                    if (visibility)
                        pending[id].Visible = value;
                    else
                        pending[id].Halftone = value;
                }

                refreshGrid();
            };

            Action<LinkRow> openDisplay = row =>
            {
                try
                {
                    Dictionary<ElementId, RevitLinkGraphicsSettings> result;
                    if (!PickDisplay(form, row, sourceViews, out result))
                        return;

                    foreach (var link in row.Instances)
                        pending[link.Id].Display = result == null ? null : result[link.Id];

                    refreshGrid();
                }
                catch (Exception ex)
                {
                    WF.MessageBox.Show(form, ex.Message, "Display Settings");
                }
            };

            grid.CellMouseClick += (sender, args) =>
            {
                if (args.RowIndex < 0 || args.ColumnIndex < 0
                    || args.Button != WF.MouseButtons.Left)
                    return;

                var row = (LinkRow)grid.Rows[args.RowIndex].Tag;

                if (args.ColumnIndex == 0 && row.IsGroup)
                {
                    row.Expanded = !row.Expanded;
                    rebuildGrid();
                }
                else if (args.ColumnIndex == 1 || args.ColumnIndex == 3)
                {
                    bool visibility = args.ColumnIndex == 1;
                    stageCheck(new[] { row }, visibility,
                        getCheck(row, visibility) != WF.CheckState.Checked);
                }
                else if (args.ColumnIndex == 5)
                {
                    openDisplay(row);
                }
            };

            grid.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != WF.Keys.Space || grid.CurrentCell == null)
                    return;

                int column = grid.CurrentCell.ColumnIndex;
                var row = (LinkRow)grid.Rows[grid.CurrentCell.RowIndex].Tag;

                if (column == 0 && row.IsGroup)
                {
                    row.Expanded = !row.Expanded;
                    rebuildGrid();
                }
                else if (column == 1 || column == 3)
                {
                    var rows = grid.SelectedRows.Cast<WF.DataGridViewRow>()
                        .Select(r => (LinkRow)r.Tag).ToList();

                    if (rows.Count == 0)
                        rows.Add(row);

                    bool visibility = column == 1;
                    stageCheck(rows, visibility,
                        rows.Any(r => getCheck(r, visibility) != WF.CheckState.Checked));
                }
                else if (column == 5)
                {
                    openDisplay(row);
                }
                else
                {
                    return;
                }

                args.Handled = true;
                args.SuppressKeyPress = true;
            };

            Func<bool> commit = () =>
            {
                if (!pending.Values.Any(p => p.HasChanges))
                    return true;

                string error;
                if (!CommitBatch(doc, targets, links, pending, out error))
                {
                    WF.MessageBox.Show(form, error, "Batch not applied");
                    return false;
                }

                batches++;
                foreach (var link in links)
                    pending[link.Id] = new PendingEdit();

                current = ReadStates(targets, links);
                refreshGrid();
                return true;
            };

            selectAll.Click += (sender, args) => grid.SelectAll();
            selectNone.Click += (sender, args) => grid.ClearSelection();

            invert.Click += (sender, args) =>
            {
                var wasSelected = new HashSet<int>(
                    grid.SelectedRows.Cast<WF.DataGridViewRow>().Select(r => r.Index));
                grid.ClearSelection();
                foreach (WF.DataGridViewRow row in grid.Rows)
                    row.Selected = !wasSelected.Contains(row.Index);
            };

            apply.Click += (sender, args) => { commit(); };
            ok.Click += (sender, args) =>
            {
                if (!commit())
                    return;

                accepted = true;
                form.Close();
            };
            cancel.Click += (sender, args) => form.Close();

            help.Click += (sender, args) => WF.MessageBox.Show(form,
                "Click + to expand a file. Editing a file row stages the same change "
                + "for all its placed instances.\n\n"
                + "Select rows, focus the Visibility or Halftone column, and press Space "
                + "to change those rows together. An indeterminate box means mixed or unavailable.\n\n"
                + "Visibility controls permanent instance hide only. Halftone is an "
                + "element override. Underlay is not available in this dialog.\n\n"
                + "Apply commits immediately. Cancel discards only unapplied changes.",
                "Revit Links Help");

            tab.Controls.Add(Layout(grid, Bar(false, selectAll, selectNone, invert, status)));
            form.Controls.Add(Layout(tabs, Bar(true, help, apply, cancel, ok)));
            form.CancelButton = cancel;

            rebuildGrid();
            form.ShowDialog(owner);
        }

        if (batches == 0)
            return accepted ? "No changes were staged." : "Cancelled. No changes were made.";

        return batches + " batch(es) committed across " + targets.Count + " selected view(s)."
            + "\nNative Underlay was not changed."
            + (accepted ? "" : "\nUnapplied changes were discarded.");
    }

    private static bool CommitBatch(
        Document doc,
        List<View> views,
        List<RevitLinkInstance> links,
        Dictionary<ElementId, PendingEdit> pending,
        out string error)
    {
        error = null;
        string location = "Starting transaction";
        var editedLinks = links.Where(l => pending[l.Id].HasChanges).ToList();

        try
        {
            using (var tx = new Transaction(doc, "Batch Revit Link Overrides"))
            {
                if (tx.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("Revit could not start the transaction.");

                try
                {
                    var options = tx.GetFailureHandlingOptions();
                    options.SetForcedModalHandling(true);
                    tx.SetFailureHandlingOptions(options);

                    foreach (View view in views)
                    {
                        foreach (RevitLinkInstance link in editedLinks)
                        {
                            location = view.Name + " / " + link.Name;
                            PendingEdit p = pending[link.Id];

                            if (p.Visible.HasValue)
                            {
                                bool hidden = link.IsHidden(view);
                                var ids = new List<ElementId> { link.Id };

                                if (p.Visible.Value && hidden)
                                    view.UnhideElements(ids);
                                else if (!p.Visible.Value && !hidden)
                                {
                                    if (!link.CanBeHidden(view))
                                        throw new InvalidOperationException(
                                            "This link instance cannot be hidden in this view.");

                                    view.HideElements(ids);
                                }
                            }

                            if (p.Halftone.HasValue)
                            {
                                OverrideGraphicSettings ogs = view.GetElementOverrides(link.Id);
                                if (ogs.Halftone != p.Halftone.Value)
                                {
                                    ogs.SetHalftone(p.Halftone.Value);
                                    view.SetElementOverrides(link.Id, ogs);
                                }
                            }

                            if (p.Display != null)
                                view.SetLinkOverrides(link.Id, p.Display);
                        }
                    }

                    location = "Committing transaction";
                    TransactionStatus result = tx.Commit();
                    if (result != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit returned: " + result);
                }
                catch
                {
                    if (tx.GetStatus() == TransactionStatus.Started)
                        tx.RollBack();
                    throw;
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            error = location + "\n\n" + ex.Message;
            return false;
        }
    }

    private static bool PickDisplay(
        WF.IWin32Window owner,
        LinkRow row,
        List<View> sources,
        out Dictionary<ElementId, RevitLinkGraphicsSettings> result)
    {
        result = null;
        Document linkedDoc = row.Instances[0].GetLinkDocument();

        using (var form = MakeForm("RVT Link Display Settings", 560, 280))
        {
            var pages = new WF.TabControl { Dock = WF.DockStyle.Fill };
            var basics = new WF.TabPage("Basics");
            pages.TabPages.Add(basics);

            var content = new WF.FlowLayoutPanel
            {
                Dock = WF.DockStyle.Fill,
                FlowDirection = WF.FlowDirection.TopDown,
                WrapContents = false,
                Padding = new WF.Padding(10)
            };

            var noChange = new WF.RadioButton { Text = "No pending change", AutoSize = true };
            var byHost = new WF.RadioButton { Text = "By Host View", AutoSize = true };
            var byLink = new WF.RadioButton { Text = "By Linked View", AutoSize = true };
            var custom = new WF.RadioButton { Text = "Custom (copy from host view)", AutoSize = true };

            var choice = new WF.ComboBox
            {
                Width = 480,
                DropDownStyle = WF.ComboBoxStyle.DropDownList
            };

            var hint = new WF.Label { Width = 480, Height = 40 };
            List<ViewChoice> linkedChoices = null;
            List<ViewChoice> customChoices = null;

            Action refreshChoices = () =>
            {
                choice.Items.Clear();
                choice.Enabled = false;

                if (byLink.Checked)
                {
                    if (linkedChoices == null)
                    {
                        linkedChoices = linkedDoc == null
                            ? new List<ViewChoice>()
                            : GraphicsViews(linkedDoc).Select(v => new ViewChoice
                            {
                                View = v,
                                Label = ViewName(v)
                            }).ToList();
                    }

                    choice.Items.AddRange(linkedChoices.Cast<object>().ToArray());
                    hint.Text = linkedChoices.Count == 0
                        ? "No linked views available. Check that the link is loaded."
                        : "Choose the view inside the linked model.";
                }
                else if (custom.Checked)
                {
                    if (customChoices == null)
                    {
                        customChoices = new List<ViewChoice>();

                        foreach (View source in sources)
                        {
                            var map = new Dictionary<ElementId, RevitLinkGraphicsSettings>();

                            foreach (var link in row.Instances)
                            {
                                var settings = TryRead(
                                    () => ReadDisplay(source, link),
                                    (RevitLinkGraphicsSettings)null);

                                if (settings != null &&
                                    settings.LinkVisibilityType.ToString() == "Custom")
                                    map.Add(link.Id, settings);
                            }

                            if (map.Count == row.Instances.Count)
                            {
                                customChoices.Add(new ViewChoice
                                {
                                    Label = ViewName(source),
                                    Settings = map
                                });
                            }
                        }
                    }

                    choice.Items.AddRange(customChoices.Cast<object>().ToArray());
                    hint.Text = customChoices.Count == 0
                        ? "No host view has an API-readable Custom override for every instance in this row."
                        : "Choose a host view. Only API-exposed Custom settings are copied.";
                }
                else
                {
                    hint.Text = byHost.Checked
                        ? "Use the settings of each target host view."
                        : "Clear the pending Display Settings edit for this row.";
                }

                choice.Enabled = choice.Items.Count > 0;
            };

            foreach (var radio in new[] { noChange, byHost, byLink, custom })
            {
                radio.CheckedChanged += (sender, args) =>
                {
                    if (((WF.RadioButton)sender).Checked)
                        refreshChoices();
                };
                content.Controls.Add(radio);
            }

            content.Controls.Add(choice);
            content.Controls.Add(hint);
            basics.Controls.Add(content);
            noChange.Checked = true;

            var ok = Button("OK");
            var cancel = Button("Cancel");
            cancel.DialogResult = WF.DialogResult.Cancel;

            ok.Click += (sender, args) =>
            {
                if ((byLink.Checked || custom.Checked) && !(choice.SelectedItem is ViewChoice))
                {
                    WF.MessageBox.Show(form, hint.Text, "Select a view");
                    return;
                }

                form.DialogResult = WF.DialogResult.OK;
            };

            form.AcceptButton = ok;
            form.CancelButton = cancel;
            form.Controls.Add(Layout(pages, Bar(true, cancel, ok)));

            if (form.ShowDialog(owner) != WF.DialogResult.OK)
                return false;

            var selected = choice.SelectedItem as ViewChoice;

            if (byHost.Checked)
            {
                result = row.Instances.ToDictionary(l => l.Id, l =>
                    new RevitLinkGraphicsSettings
                    {
                        LinkVisibilityType = LinkVisibility.ByHostView
                    });
            }
            else if (byLink.Checked)
            {
                result = row.Instances.ToDictionary(l => l.Id, l =>
                    new RevitLinkGraphicsSettings
                    {
                        LinkVisibilityType = LinkVisibility.ByLinkView,
                        LinkedViewId = selected.View.Id
                    });
            }
            else if (custom.Checked)
            {
                result = selected.Settings;
            }

            return true;
        }
    }

    private static List<View> PickViews(
        WF.IWin32Window owner,
        List<View> views,
        HashSet<ElementId> selected,
        ElementId active,
        int excluded)
    {
        using (var form = MakeForm("Select target host views", 670, 470))
        {
            var list = new WF.CheckedListBox
            {
                Dock = WF.DockStyle.Fill,
                CheckOnClick = true,
                HorizontalScrollbar = true
            };

            bool hasSelectedViews = views.Any(v => selected.Contains(v.Id));
            foreach (View view in views)
            {
                list.Items.Add(
                    new ViewChoice { View = view, Label = ViewName(view) },
                    hasSelectedViews ? selected.Contains(view.Id) : view.Id == active);
            }

            var next = Button("Next");
            var cancel = Button("Cancel");
            cancel.DialogResult = WF.DialogResult.Cancel;

            next.Click += (sender, args) =>
            {
                if (list.CheckedItems.Count == 0)
                    WF.MessageBox.Show(form, "Select at least one target view.");
                else
                    form.DialogResult = WF.DialogResult.OK;
            };

            var note = new WF.Label
            {
                Text = excluded + " view(s) excluded: template controls Revit Links.",
                AutoSize = true,
                Padding = new WF.Padding(4, 6, 4, 0)
            };

            form.AcceptButton = next;
            form.CancelButton = cancel;
            form.Controls.Add(Layout(list, Bar(true, cancel, next, note)));

            if (form.ShowDialog(owner) != WF.DialogResult.OK)
                return null;

            return list.CheckedItems.Cast<ViewChoice>().Select(c => c.View).ToList();
        }
    }

    private static Dictionary<ElementId, CurrentState> ReadStates(
        List<View> targets, List<RevitLinkInstance> links)
    {
        return links.ToDictionary(l => l.Id, l => new CurrentState
        {
            Visibility = targets.Select(v =>
                TryRead<bool?>(() => !l.IsHidden(v), null)).ToArray(),

            Halftone = targets.Select(v =>
                TryRead<bool?>(() => v.GetElementOverrides(l.Id).Halftone, null)).ToArray(),

            Display = targets.Select(v =>
                TryRead(() => DisplayName(ReadDisplay(v, l)), "Unavailable")).ToArray()
        });
    }

    private static T TryRead<T>(Func<T> read, T fallback)
    {
        try { return read(); }
        catch (Autodesk.Revit.Exceptions.ArgumentException) { return fallback; }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException) { return fallback; }
        catch (System.ArgumentException) { return fallback; }
        catch (System.InvalidOperationException) { return fallback; }
    }

    private static RevitLinkGraphicsSettings ReadDisplay(View view, RevitLinkInstance link)
    {
        return view.GetLinkOverrides(link.Id) ?? view.GetLinkOverrides(link.GetTypeId());
    }

    private static string DisplayName(RevitLinkGraphicsSettings settings)
    {
        if (settings == null || settings.LinkVisibilityType == LinkVisibility.ByHostView)
            return "By Host View";

        if (settings.LinkVisibilityType == LinkVisibility.ByLinkView)
            return "By Linked View";

        return settings.LinkVisibilityType.ToString();
    }

    private static List<View> GraphicsViews(Document doc)
    {
        return new FilteredElementCollector(doc)
            .OfClass(typeof(View)).Cast<View>()
            .Where(v => !v.IsTemplate && v.AreGraphicsOverridesAllowed())
            .OrderBy(v => v.ViewType.ToString())
            .ThenBy(v => v.Name)
            .ToList();
    }

    private static bool TemplateControlsLinks(Document doc, View view)
    {
        if (view.ViewTemplateId.Equals(ElementId.InvalidElementId))
            return false;

        var template = doc.GetElement(view.ViewTemplateId) as View;
        BuiltInParameter parameter;

        // If the parameter or template cannot be resolved, exclude the view.
        if (template == null || !Enum.TryParse("VIS_GRAPHICS_RVT_LINKS", out parameter))
            return true;

        var id = new ElementId(parameter);
        return template.GetTemplateParameterIds().Contains(id)
            && !template.GetNonControlledTemplateParameterIds().Contains(id);
    }

    private static string ViewName(View view)
    {
        return view.ViewType + " | " + view.Name + " [" + view.Id.Value + "]";
    }

    private static void AddGridRow(WF.DataGridView grid, LinkRow row)
    {
        int i = grid.Rows.Add(
            row.IsGroup ? (row.Expanded ? "-" : "+") : "",
            WF.CheckState.Unchecked,
            row.Name,
            WF.CheckState.Unchecked,
            "Native only",
            "");

        grid.Rows[i].Tag = row;
        grid.Rows[i].Cells[1].ToolTipText =
            "Permanent instance visibility only; other view rules may still hide the link.";
        grid.Rows[i].Cells[3].ToolTipText =
            "Element-level halftone override, not the native Revit Links halftone flag.";
        grid.Rows[i].Cells[4].ToolTipText =
            "Edit Underlay in Revit's native Visibility/Graphics dialog.";
    }

    private static WF.Form MakeForm(string title, int width, int height)
    {
        return new WF.Form
        {
            Text = title,
            ClientSize = new SD.Size(width, height),
            MinimumSize = new SD.Size(Math.Min(width, 560), Math.Min(height, 315)),
            StartPosition = WF.FormStartPosition.CenterParent,
            MinimizeBox = false,
            ShowInTaskbar = false
        };
    }

    private static WF.Button Button(string text)
    {
        return new WF.Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new SD.Size(72, 24)
        };
    }

    private static WF.FlowLayoutPanel Bar(bool alignRight, params WF.Control[] controls)
    {
        var bar = new WF.FlowLayoutPanel
        {
            Dock = WF.DockStyle.Fill,
            WrapContents = false,
            Padding = new WF.Padding(4),
            FlowDirection = alignRight
                ? WF.FlowDirection.RightToLeft
                : WF.FlowDirection.LeftToRight
        };

        bar.Controls.AddRange(controls);
        return bar;
    }

    private static WF.TableLayoutPanel Layout(WF.Control body, WF.Control footer)
    {
        var layout = new WF.TableLayoutPanel
        {
            Dock = WF.DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new WF.Padding(5)
        };

        layout.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100));
        layout.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100));
        layout.RowStyles.Add(new WF.RowStyle(WF.SizeType.Absolute, 41));
        layout.Controls.Add(body, 0, 0);
        layout.Controls.Add(footer, 0, 1);
        return layout;
    }

    private static WF.DataGridViewTextBoxColumn TextColumn(string text, int width)
    {
        return new WF.DataGridViewTextBoxColumn
        {
            HeaderText = text,
            Width = width,
            SortMode = WF.DataGridViewColumnSortMode.NotSortable
        };
    }

    private static WF.DataGridViewCheckBoxColumn CheckColumn(string text, int width)
    {
        return new WF.DataGridViewCheckBoxColumn(true)
        {
            HeaderText = text,
            Width = width,
            SortMode = WF.DataGridViewColumnSortMode.NotSortable,
            TrueValue = WF.CheckState.Checked,
            FalseValue = WF.CheckState.Unchecked,
            IndeterminateValue = WF.CheckState.Indeterminate
        };
    }
}