using System.ComponentModel;
using System.Windows.Forms.Design;
using Xunit;

namespace NetForms.Tests;

public sealed class ComponentEditorTests
{
    [Editor(typeof(ExampleEditor), typeof(ComponentEditor))]
    public sealed class Target : Component
    {
        public string Value { get; set; } = "before";
        public bool DisposedByEditor { get; private set; }
        protected override void Dispose(bool disposing) { DisposedByEditor |= disposing; base.Dispose(disposing); }
    }

    public sealed class ExampleEditor : WindowsFormsComponentEditor
    {
        protected override Type[] GetComponentEditorPages() => [typeof(Page), typeof(Page)];
        protected override int GetInitialComponentEditorPageIndex() => 1;
    }

    public sealed class Page : ComponentEditorPage
    {
        public int Loads, Saves, Notifications, HelpCount;
        public bool Intercept;
        public string Draft = "";
        public override string Title => "Options";
        public override bool SupportsHelp() => true;
        public override void ShowHelp() => HelpCount++;
        public override bool IsPageMessage(ref Message msg) => Intercept;
        public void UpdateDraft(string text) { Draft = text; SetDirty(); }
        protected override void LoadComponent()
        {
            Assert.True(IsLoading());
            Assert.Equal(Loads == 0, IsFirstActivate());
            Loads++;
            UpdateDraft(Assert.IsType<Target>(GetSelectedComponent()).Value);
        }
        protected override void SaveComponent()
        {
            Saves++;
            Assert.IsType<Target>(Component).Value = Draft;
        }
        public override void OnApplyComplete()
        {
            Notifications++;
            base.OnApplyComplete();
        }
    }

    private static Button Button(Form form, string name) =>
        form.Controls.OfType<Button>().Single(b => b.Text == SystemStrings.Get(name));

    [Fact]
    public void PropertyGridLoadsOnlyActivePageAndCommitsOnSelectionApplyAndOk()
    {
        var host = TestPlatform.Install();
        using var target = new Target();
        using var grid = new PropertyGrid { SelectedObject = target };
        var show = grid.Controls.OfType<ToolStrip>().Single().Items.OfType<ToolStripButton>()
            .Single(b => b.Text == SystemStrings.Get("Property Pages"));
        Assert.True(show.Enabled);
        Page[] pages = [];
        host.OnMessageLoop = () =>
        {
            var form = Assert.IsType<ComponentEditorForm>(Form.ActiveForm);
            var selector = form.Controls.OfType<TreeView>().Single();
            pages = form.Controls.OfType<Panel>().Single().Controls.OfType<Page>().OrderBy(p => p.TabIndex).ToArray();
            Assert.Equal(2, pages.Length);
            Assert.Equal(1, selector.SelectedNode!.Index);
            Assert.Equal(0, pages[0].Loads);
            Assert.Equal(1, pages[1].Loads);
            var apply = Button(form, "&Apply");
            Assert.False(apply.Enabled);
            Button(form, "Help").PerformClick();
            Assert.Equal(1, pages[1].HelpCount);
            pages[1].Intercept = true;
            Message msg = default;
            Assert.True(form.PreProcessMessage(ref msg));
            pages[1].CommitOnDeactivate = true;
            pages[1].UpdateDraft("first");
            Assert.True(apply.Enabled);
            selector.SelectedNode = selector.Nodes[0];
            Assert.False(apply.Enabled);
            Assert.False(pages[1].Visible);
            Assert.True(pages[0].Visible);
            Assert.Equal("first", target.Value);
            Assert.Equal("first", pages[0].Draft);
            Assert.Equal(1, pages[1].Saves);
            Assert.Equal(0, pages[0].Saves);
            pages[0].UpdateDraft("second");
            apply.PerformClick();
            Assert.Equal("second", target.Value);
            Assert.All(pages, p => Assert.Equal(2, p.Notifications));
            selector.SelectedNode = selector.Nodes[1];
            Assert.Equal(2, pages[1].Loads);
            Assert.Equal("second", pages[1].Draft);
            pages[1].UpdateDraft("last");
            Button(form, "OK").PerformClick();
        };
        show.PerformClick();
        Assert.Equal("last", target.Value);
        Assert.All(pages, p => Assert.True(p.IsDisposed));
        Assert.False(target.DisposedByEditor);
    }

    [Fact]
    public void CancelDiscardsPendingChangesAndBadPageTypesAreRejected()
    {
        var host = TestPlatform.Install();
        using var target = new Target();
        Assert.Throws<ArgumentException>(() => new ComponentEditorForm(new object(), [typeof(Page)]));
        Assert.Throws<InvalidCastException>(() => new ComponentEditorForm(target, [typeof(Button)]));
        using var editor = new ComponentEditorForm(target, [typeof(Page)]);
        host.OnMessageLoop = () =>
        {
            var page = editor.Controls.OfType<Panel>().Single().Controls.OfType<Page>().Single();
            page.UpdateDraft("discard me");
            Button(editor, "Cancel").PerformClick();
        };
        Assert.Equal(DialogResult.Cancel, editor.ShowForm());
        Assert.Equal("before", target.Value);
    }

    [Fact]
    public void ThreadExceptionDetailsExpandCollapseAndContinueWithoutExiting()
    {
        var host = TestPlatform.Install();
        host.OnMessageLoop = () =>
        {
            var dialog = Assert.IsType<ThreadExceptionDialog>(Form.ActiveForm);
            var details = dialog.Controls.OfType<TextBox>().Single();
            Assert.True(details.ReadOnly);
            Assert.False(details.Visible);
            Assert.Contains("example & detail", details.Text);
            int height = dialog.ClientSize.Height;
            var toggle = Button(dialog, "&Details");
            toggle.PerformClick();
            Assert.True(details.Visible);
            Assert.True(dialog.ClientSize.Height > height);
            toggle.PerformClick();
            Assert.False(details.Visible);
            Assert.Equal(height, dialog.ClientSize.Height);
            Assert.Same(dialog.AcceptButton, dialog.CancelButton);
            Assert.Equal(DialogResult.Cancel, dialog.AcceptButton!.DialogResult);
            dialog.AcceptButton.PerformClick();
        };
        Application.OnThreadException(new InvalidOperationException("example & detail"));
        Assert.Null(host.OnMessageLoop);
        using var warning = new ThreadExceptionDialog(new WarningException("warning", "topic", "id"));
        Assert.Equal(DialogResult.Yes, Button(warning, "Help").DialogResult);
        Assert.DoesNotContain(warning.Controls.OfType<Button>(), b => b.DialogResult == DialogResult.Abort);
    }
}
