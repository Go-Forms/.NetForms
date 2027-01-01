# Changelog

## 0.3.0

- New projects reference NetForms 0.2.0.
- Switch languages, edit translated properties and undo changes to the form's resource files.
- Resize or hide the toolbox and property grid, drag controls onto the form and record keyboard shortcuts.
- Edit classic menus, toolbars, status panels and DataGrid styles. Pick an ImageList entry by thumbnail or load a cursor from a .cur file.
- Place a WebBrowser and set its URL without fetching the page in the designer.

## 0.2.5

- New projects reference NetForms 0.1.5 (nested submenus stay open while the mouse travels to them).

## 0.2.4

- New projects reference NetForms 0.1.4.
- **Smart tags:** the ◂ arrow of a selected control opens its Tasks panel — properties, editors and commands (Dock in
  Parent Container, Add Tab, Add Column, Embed in ToolStripContainer, Insert Standard Items).
- **Document Outline:** the controls as a tree in the left pane's *Outline* tab — select, move into a container,
  reorder (z-order) by dragging.
- **TreeNode Editor:** a TreeView's nodes as a tree — add, delete, move, indent — with each node's Name, pictures,
  Tag, ToolTipText and Checked.
- **Visual editors:** Anchor (bars around a box), Dock (the six places), a color picker (Custom, Web, System) and a
  font picker (family, size, styles, sample) behind **▾** in the property grid.
- **Data binding:** pick a class of your project as a grid's or list's `DataSource` (a binding source and the grid's
  columns are made, as in Visual Studio); `DisplayMember`/`ValueMember`/`DataMember`/`DataPropertyName` suggest its
  properties; bind `Text`, `Checked`, `Value`… in the new **(DataBindings)** group.
- **SplitContainer:** drag its splitter on the canvas to set `SplitterDistance` (it used to move the whole control);
  the splitter no longer drifts when the form or the container is resized.
- **Selection rectangle:** drag on the form (or inside a selected panel) to select the controls it touches; a selected
  panel moves by its ✥ glyph.
- **ToolStripContainer:** strips go into its side panels (the row they are dropped on, or a new one past the last;
  dragged from side to side), other controls into its middle; the code is what Visual Studio writes.
- **Strip items of every kind:** the Items editor picks the kind of a new item (combo box, text box, progress bar,
  label, drop-down or split button, separator…); *Edit Items…* in a strip's context menu.
- **Pictures:** **…** beside `Image`, `BackgroundImage`, `Icon` picks a file, kept in the form's `.resx` as Visual
  Studio keeps it; the grid shows a thumbnail. An ImageList's pictures are added, named, reordered and removed.
- **Fixed:** a form with an ImageList's pictures in its `.resx` did not open in the designer.

## 0.2.3

- **Columns:** a click on a DataGridView or ListView column header selects the column; the property grid edits it, and
  **ColumnType** changes a DataGridView column to a check box, combo box, button, image or link column.
- New projects reference NetForms 0.1.3.
- **FlowLayoutPanel:** controls are added in order (they came out reversed), a drag reorders them with a mark showing
  where they go, the arrow keys move one back or forth.
- **Menus open on the canvas:** a click on a menu item shows its drop-down (sub-menus beside it), a ContextMenuStrip
  selected in the tray opens over the form; any item, however deep, can be selected and given a Click handler and its
  properties.
- **ToolTip on toolTip1** and the other properties of extender providers (HelpProvider, ErrorProvider,
  FlowLayoutPanel's FlowBreak) are in the property grid.

## 0.2.2

- **TableLayoutPanel is laid out by cells.** A control dropped or dragged into a table goes to the cell under the mouse
  (highlighted while dragging); onto a taken cell the two controls swap; the arrow keys move from cell to cell; a full
  table grows. Before, controls only flowed into the next free cell and could not be moved inside the table.
- **Columns and rows:** the cells are drawn dashed; drag the boundary between two columns or rows to resize them;
  **Columns** and **Rows** (…) in the property grid edit each one's size type (Absolute / Percent / AutoSize) and size,
  insert, remove and reorder them, the controls going along. Right-click in a table: insert or delete a column or row.
  A control in a table has **Column**, **Row**, **ColumnSpan** and **RowSpan** in the property grid.
- New projects reference NetForms 0.1.2.

## 0.2.1

- **Fixed: PrintPreviewDialog could not be added** from the toolbox; it now goes to the component tray, as in Visual
  Studio.
- New projects reference NetForms 0.1.1.

## 0.2.0

- **Fixed: changes made in the code were undone by the designer.** With the designer and the form's code open side by
  side, moving a control wrote back the copy of `MainForm.cs` and `MainForm.Designer.cs` the designer had read when it
  opened, and so did the reload after each build. The designer now reads both files again before every change and
  writes only what the change touched.
- **NetForms: Run** saves the unsaved files before `dotnet run`; a change in the designer saves the form's open code
  first.
- No longer a preview: new projects reference NetForms 0.1.0, the first stable release.

## 0.1.7

- **BindingNavigator** in the toolbox (*Data*): dropped on a form it comes with its standard items — move first, previous,
  position, count, next, last, add, delete — each a component of the form, as in Visual Studio.
- **Splitter**, **DomainUpDown** and **HelpProvider** in the toolbox; a HelpProvider adds *HelpString*, *HelpKeyword*,
  *HelpNavigator* and *ShowHelp* to every control of the form.
- A form's **PrintPreviewDialog** is shown in the component tray.
- The **NetForms.ExtraControls** package (toggle switch, rating stars, round progress, gradient panel, colour picker,
  countdown timer) can be added with **NetForms: Add Control Library… → NuGet package…**.
- New projects reference NetForms 0.1.0-preview.8.

## 0.1.6

- **The project's own controls in the toolbox**: its controls, user controls and components from the last build, in a
  **<Project> Components** group at the top, as in Visual Studio - live on the canvas, with their properties, events and
  painting. After a build (terminal, F5, or **↻** in the toolbox) the designer reloads them by itself.
- **NetForms: Add Control Library…** (also **+ Control Library…** in the toolbox and the `.csproj` context menu): a NuGet
  package (search nuget.org, pick a version), a `.dll` (copied into `libs/`), a local `.nupkg` or feed (added to
  `nuget.config`), another project (`dotnet add reference`), a folder of this project (a group of its own), or a package
  the project already references. The library is checked before it is added - without running its code - and you tick
  the controls to show, with their `[ToolboxBitmap]` icons. Libraries added before are offered first.
- **NetForms: Remove Control Library** (from the toolbox, or from the project too) and **NetForms: Rescan Toolbox**.
- The toolbox groups live in `.vscode/netforms.json` - commit it and colleagues get the same toolbox.
- **Restricted Mode:** the project's controls are listed from their metadata, greyed out; none of their code runs.
- A control whose constructor or `OnPaint` throws is a **red cross with the error**; the form still opens.
- A placeholder (a control of an unknown type) keeps its constructor arguments: `new MyGauge(components)` was written
  back as `new MyGauge()`.
- New projects reference NetForms 0.1.0-preview.7. How to add libraries, step by step:
  [Control libraries in the designer](https://go-forms.github.io/.NetForms/docs/control-libraries.html).

## 0.1.5

- **Copy, cut, paste and duplicate** controls: Ctrl+C / Ctrl+X / Ctrl+V / Ctrl+D (and VS Code's Edit menu). A copy
  carries everything inside it - child controls, a SplitContainer's panels, menu and tool strip items, columns,
  TableLayoutPanel cells and styles, list items - and pastes into another form too. A pasted control keeps its name
  when the form has it free (else `button2`), its handlers when pasted into the form it came from, and moves down and
  right when it would lie exactly on a control already there.
- **Context menu** on the canvas, the tray and the form's title, as in Visual Studio: View Code, Cut, Copy, Paste,
  Duplicate, Delete, Bring to Front, Send to Back, Lock Controls, Select the parent, Properties; on the form, Set as
  Startup Form.
- **New Form…** offers forms made for a purpose besides the empty one: Dialog, About Box, Login Form, Splash Screen
  (new templates `netforms-dialog`, `netforms-aboutbox`, `netforms-login`, `netforms-splash`).
- **NetForms: Set as Startup Form** points `Application.Run` in `Program.cs` at the form (Explorer context menu of a
  `*.Designer.cs`, the canvas' context menu).
- **NetForms: Publish Application…**: `dotnet publish` for Windows or Linux, x64 or ARM64, self-contained or
  framework-dependent, into `publish/<rid>` next to the project, then shows the folder.
- **NetForms: Check for Updates…** lists what is behind and updates what you tick: the NetForms package of the
  workspace's projects (to the newest on NuGet), the `dotnet new` templates, this extension (the `.vsix` of the newest
  GitHub release, then a reload) and the .NET SDK (the update command - winget, apt, dnf or Microsoft's install script
  - is typed into a terminal for you to check and run). The same check runs once a day and only speaks when there is
  something (`netforms.checkForUpdates`). New Project/New Form accept templates newer than the extension's.
- The property grid offers the form's buttons for `AcceptButton` and `CancelButton` (an `IButtonControl`, not a
  component type); before, the name typed there was quietly dropped.
- New projects reference NetForms 0.1.0-preview.6.

## 0.1.4

- TabControl: a click on a tab header on the canvas brings its page to the front, so the controls of every page can
  be laid out in the designer (as in Visual Studio, the choice is written as `SelectedIndex`). A click in the
  toolbox with the TabControl selected adds the control to the page it shows.
- TabPages, the Items of a MenuStrip, ToolStrip, StatusStrip or ContextMenuStrip, a menu item's DropDownItems,
  ListView.Columns and DataGridView.Columns open a collection editor that lists the elements by their captions
  (`Приход`, not `TabPage: {Приход}`): rename, add, remove and reorder them; a renamed tab page keeps its
  controls, a removed one takes them along, `-` adds a separator to a menu. Before, OK failed with
  "Unable to cast object of type 'System.String' to type 'System.Windows.Forms.TabPage'".
- New projects reference NetForms 0.1.0-preview.5.

## 0.1.3

- A DataGridView on the canvas shows its row for new records (the star in the row header), as the Visual Studio
  designer does: NetForms 0.1.0-preview.4 makes it a real row.
- New projects reference NetForms 0.1.0-preview.4.

## 0.1.2

- The property grid keeps its place while you edit: after a change the selection, the scroll position, an open
  flags drop-down (Anchor: Top, then Left, then Right without looking for it again) and the field Tab moved to
  stay as they were. Before, each change reloaded the form a moment later, selected the form and rebuilt the
  grid from the top.
- Renaming a control keeps it selected under its new name.
- New projects reference NetForms 0.1.0-preview.3.

## 0.1.1

- Events tab: a **+** button creates the handler with the default name in one click (no need to type the
  name and press Enter) and opens it; **✕** unbinds a handler, the method stays in the code.
- New projects reference NetForms 0.1.0-preview.2 (data binding and grid editing, see the NetForms changelog).

## 0.1.0 — first preview

- Visual designer for `*.Designer.cs`: canvas painted by NetForms, toolbox, component tray,
  properties and events, snap lines, Format commands, lock, tab order, undo/redo.
- F7 / Shift+F7 between code and designer; renaming a control renames its uses in code.
- New Project / New Form / New User Control with `dotnet new` and the NetForms.Templates package from NuGet
  (installed on first use); new projects reference the NetForms package.
- Convert WinForms Project…: report, then switch the project to NetForms.
- English and Russian interface.
- One package per platform (Windows and Linux, x64 and arm64; macOS builds are untested).
