using System;
using System.Collections;
using System.ComponentModel;

namespace System.Windows.Forms
{
    public interface IComponentEditorPageSite
    {
        Control GetControl();
        void SetDirty();
    }
}

namespace System.Windows.Forms.Design
{
    public interface IWindowsFormsEditorService
    {
        void CloseDropDown();
        void DropDownControl(Control control);
        DialogResult ShowDialog(Form dialog);
    }

    public interface IUIService
    {
        IDictionary Styles { get; }
        bool CanShowComponentEditor(object component);
        IWin32Window? GetDialogOwnerWindow();
        void SetUIDirty();
        bool ShowComponentEditor(object component, IWin32Window? parent);
        DialogResult ShowDialog(Form form);
        void ShowError(string message);
        void ShowError(Exception ex);
        void ShowError(Exception ex, string message);
        void ShowMessage(string message);
        void ShowMessage(string message, string caption);
        DialogResult ShowMessage(string message, string caption, MessageBoxButtons buttons);
        bool ShowToolWindow(Guid toolWindow);
    }

    public abstract class WindowsFormsComponentEditor : ComponentEditor
    {
        public override bool EditComponent(ITypeDescriptorContext? context, object component) =>
            EditComponent(context, component, null);

        public bool EditComponent(object component, IWin32Window? owner) =>
            EditComponent(null, component, owner);

        public virtual bool EditComponent(ITypeDescriptorContext? context, object component, IWin32Window? owner)
        {
            var pages = GetComponentEditorPages();
            if (pages == null || pages.Length == 0) return false;
            using var form = new ComponentEditorForm(component, pages);
            return form.ShowForm(owner, GetInitialComponentEditorPageIndex()) == DialogResult.OK;
        }

        protected virtual Type[]? GetComponentEditorPages() => null;
        protected virtual int GetInitialComponentEditorPageIndex() => 0;
    }
}
