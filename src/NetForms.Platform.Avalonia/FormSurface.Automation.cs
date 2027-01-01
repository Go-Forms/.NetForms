using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace NetForms.Platform.Avalonia;

internal sealed partial class FormSurface
{
    private ConditionalWeakTable<IAccessibleNode, SurfacePeer>? _peers;
    private IAccessibleNode? _root;

    protected override AutomationPeer OnCreateAutomationPeer()
    {
        if (_host.AutomationRoot is not { } node) return new ControlAutomationPeer(this);
        _root = node;
        _peers = new();
        return GetPeer(node);
    }

    private SurfacePeer GetPeer(IAccessibleNode node) => _peers!.GetValue(node, value => new SurfacePeer(this, value));

    internal bool NotifyAccessibility(IAccessibleNode source, AccessibilityChange change, string? text)
    {
        if (_peers == null || !_peers.TryGetValue(source, out var peer)) return false;
        peer.Notify(change, text);
        return true;
    }

    // One Avalonia surface hosts the entire form. Give each virtual child its own peer and resolve
    // patterns from that child rather than from the shared control.
    private sealed class SurfacePeer(FormSurface surface, IAccessibleNode node) : ControlAutomationPeer(surface)
    {
        private string? _name = node.Name;
        private string? _value;
        private int _state = node.StateFlags;
        private bool Root => ReferenceEquals(surface._root, node);
        private bool Has(int flags) => (node.StateFlags & flags) != 0;
        private bool ReadOnly => Has(64 | 0x20000000);
        private bool Password => Has(0x20000000);

        protected override string? GetAutomationIdCore() => node.AutomationId;
        protected override string GetClassNameCore() => node.ClassName;
        protected override string? GetNameCore() => node.Name;
        protected override string? GetAccessKeyCore() => node.KeyboardShortcut;
        protected override string? GetHelpTextCore() => node.Description;
        protected override bool IsEnabledCore() => Owner.IsEffectivelyEnabled && !Has(1);
        protected override bool IsKeyboardFocusableCore() => Has(0x100000);
        protected override bool HasKeyboardFocusCore() => Has(4);
        protected override bool IsOffscreenCore() => Has(0x18000) || base.IsOffscreenCore();
        protected override AutomationLiveSetting GetLiveSettingCore() => (AutomationLiveSetting)node.LiveSetting;
        protected override void SetFocusCore()
        {
            EnsureEnabled();
            surface.Focus();
            node.Focus();
        }

        protected override Rect GetBoundingRectangleCore()
        {
            var surfaceRect = base.GetBoundingRectangleCore();
            if (Root || surface._root == null) return surfaceRect;
            var bounds = node.Bounds;
            var root = surface._root.Bounds;
            return new Rect(surfaceRect.X + bounds.X - root.X, surfaceRect.Y + bounds.Y - root.Y,
                bounds.Width, bounds.Height);
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => node.RoleId switch
        {
            1 => AutomationControlType.TitleBar, 2 => AutomationControlType.MenuBar,
            3 => AutomationControlType.ScrollBar, 9 or 18 => AutomationControlType.Window,
            10 or 16 => AutomationControlType.Pane, 11 => AutomationControlType.Menu,
            12 => AutomationControlType.MenuItem, 13 => AutomationControlType.ToolTip,
            15 => AutomationControlType.Document, 20 => AutomationControlType.Group,
            21 => AutomationControlType.Separator, 22 => AutomationControlType.ToolBar,
            23 => AutomationControlType.StatusBar, 24 => AutomationControlType.DataGrid,
            25 or 26 => AutomationControlType.HeaderItem, 27 or 28 or 29 => AutomationControlType.DataItem,
            30 => AutomationControlType.Hyperlink, 33 => AutomationControlType.List,
            34 => AutomationControlType.ListItem, 35 => AutomationControlType.Tree,
            36 => AutomationControlType.TreeItem, 37 => AutomationControlType.TabItem,
            40 => AutomationControlType.Image, 41 => AutomationControlType.Text,
            42 => AutomationControlType.Edit, 43 or 56 or 57 => AutomationControlType.Button,
            44 => AutomationControlType.CheckBox, 45 => AutomationControlType.RadioButton,
            46 or 47 => AutomationControlType.ComboBox, 48 => AutomationControlType.ProgressBar,
            51 => AutomationControlType.Slider, 52 => AutomationControlType.Spinner,
            60 => AutomationControlType.Tab, 62 => AutomationControlType.SplitButton,
            _ => AutomationControlType.Custom
        };

        protected override IReadOnlyList<AutomationPeer> GetChildrenCore()
        {
            var result = new List<AutomationPeer>();
            int count = node.GetChildCount();
            for (int i = 0; i < count; i++)
            {
                if (node.ChildAt(i) is { } child && !ReferenceEquals(child, node) && !ReferenceEquals(child, surface._root))
                    result.Add(surface.GetPeer(child));
            }
            return result;
        }

        protected override object? GetProviderCore(Type providerType)
        {
            if (providerType == typeof(IInvokeProvider) && node.DefaultAction != null)
                return new InvokePattern(this, node);
            if (providerType == typeof(IToggleProvider) && node.RoleId is 44 or 45)
                return new TogglePattern(this, node);
            if (providerType == typeof(IValueProvider) && node.RoleId is 42 or 46 or 52 or 29 && !Password)
            {
                _value = node.Value;
                return new ValuePattern(this, node);
            }
            if (providerType == typeof(IRangeValueProvider) && node.Range.HasValue)
                return new RangePattern(this, node);
            if (providerType == typeof(IExpandCollapseProvider) && (Has(512 | 1024) || node.RoleId == 46))
                return new ExpansionPattern(this, node);
            return base.GetProviderCore(providerType);
        }

        internal void Notify(AccessibilityChange change, string? text)
        {
            int state = node.StateFlags;
            if (change == AccessibilityChange.Children)
            {
                InvalidateChildren();
                return;
            }
            if (change == AccessibilityChange.Notification)
                RaisePropertyChangedEvent(AutomationElementIdentifiers.ItemStatusProperty, null, text ?? node.Name);
            if (_name != node.Name)
            {
                string? old = _name;
                _name = node.Name;
                RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, old, _name);
            }
            if (Password) _value = null;
            else if (change == AccessibilityChange.Value && node.RoleId is 42 or 46 or 52 or 29)
            {
                string? old = _value;
                _value = node.Value;
                if (old != _value) RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, old, _value);
            }
            if (Toggle(_state) != Toggle(state))
                RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, Toggle(_state), Toggle(state));
            if (Expansion(_state) != Expansion(state))
                RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, Expansion(_state), Expansion(state));
            _state = state;
        }

        private static ToggleState Toggle(int flags) => (flags & 32) != 0 ? ToggleState.Indeterminate :
            (flags & 16) != 0 ? ToggleState.On : ToggleState.Off;
        private static ExpandCollapseState Expansion(int flags) =>
            (flags & 512) != 0 ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        private sealed class InvokePattern(SurfacePeer peer, IAccessibleNode source) : IInvokeProvider
        {
            public void Invoke() { peer.EnsureEnabled(); source.DoDefaultAction(); }
        }

        private sealed class TogglePattern(SurfacePeer peer, IAccessibleNode source) : IToggleProvider
        {
            public ToggleState ToggleState => SurfacePeer.Toggle(source.StateFlags);
            public void Toggle() { peer.EnsureEnabled(); source.DoDefaultAction(); }
        }

        private sealed class ValuePattern(SurfacePeer peer, IAccessibleNode source) : IValueProvider
        {
            public bool IsReadOnly => peer.ReadOnly;
            public string Value => peer.Password ? "" : source.Value ?? "";
            public void SetValue(string? value)
            {
                peer.EnsureEnabled();
                if (IsReadOnly) throw new InvalidOperationException("The value is read-only.");
                source.Value = value;
            }
        }

        private sealed class RangePattern(SurfacePeer peer, IAccessibleNode source) : IRangeValueProvider
        {
            private AccessibleRange Range => source.Range!.Value;
            public bool IsReadOnly => Range.ReadOnly;
            public double Value => Range.Value;
            public double Minimum => Range.Minimum;
            public double Maximum => Range.Maximum;
            public double SmallChange => Range.SmallChange;
            public double LargeChange => Range.LargeChange;
            public void SetValue(double value) { peer.EnsureEnabled(); source.SetRangeValue(value); }
        }

        private sealed class ExpansionPattern(SurfacePeer peer, IAccessibleNode source) : IExpandCollapseProvider
        {
            public bool ShowsMenu => (source.StateFlags & 0x40000000) != 0;
            public ExpandCollapseState ExpandCollapseState => Expansion(source.StateFlags);
            public void Expand() { peer.EnsureEnabled(); if (ExpandCollapseState == ExpandCollapseState.Collapsed) source.DoDefaultAction(); }
            public void Collapse() { peer.EnsureEnabled(); if (ExpandCollapseState == ExpandCollapseState.Expanded) source.DoDefaultAction(); }
        }
    }
}
