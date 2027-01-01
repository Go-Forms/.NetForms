namespace System.Windows.Forms.Design;

public sealed class MenuCommands : StandardCommands
{
    private static readonly Guid ContextMenuGroup = new("74d21312-2aee-11d1-8bfb-00a0c90f26f7");
    private static readonly Guid DesignerGroup = new("74d21313-2aee-11d1-8bfb-00a0c90f26f7");
    private static readonly Guid EditorGroup = new("1496a755-94de-11d0-8c3f-00c04fc2aae2");
    private static readonly Guid StandardGroup = new("5efc7975-14bc-11cf-9b2b-00aa00573819");

    public static readonly CommandID SelectionMenu = new(ContextMenuGroup, 1280);
    public static readonly CommandID ContainerMenu = new(ContextMenuGroup, 1281);
    public static readonly CommandID TraySelectionMenu = new(ContextMenuGroup, 1283);
    public static readonly CommandID ComponentTrayMenu = new(ContextMenuGroup, 1286);
    public static readonly CommandID DesignerProperties = new(DesignerGroup, 4097);
    public static readonly CommandID KeyCancel = new(EditorGroup, 103);
    public static readonly CommandID KeyReverseCancel = new(DesignerGroup, 16385);
    public static readonly CommandID KeyInvokeSmartTag = new(EditorGroup, 147);
    public static readonly CommandID KeyDefaultAction = new(EditorGroup, 3);
    public static readonly CommandID KeyMoveUp = new(EditorGroup, 11);
    public static readonly CommandID KeyMoveDown = new(EditorGroup, 13);
    public static readonly CommandID KeyMoveLeft = new(EditorGroup, 7);
    public static readonly CommandID KeyMoveRight = new(EditorGroup, 9);
    public static readonly CommandID KeyNudgeUp = new(EditorGroup, 1227);
    public static readonly CommandID KeyNudgeDown = new(EditorGroup, 1225);
    public static readonly CommandID KeyNudgeLeft = new(EditorGroup, 1224);
    public static readonly CommandID KeyNudgeRight = new(EditorGroup, 1226);
    public static readonly CommandID KeySizeWidthIncrease = new(EditorGroup, 10);
    public static readonly CommandID KeySizeHeightIncrease = new(EditorGroup, 12);
    public static readonly CommandID KeySizeWidthDecrease = new(EditorGroup, 8);
    public static readonly CommandID KeySizeHeightDecrease = new(EditorGroup, 14);
    public static readonly CommandID KeyNudgeWidthIncrease = new(EditorGroup, 1231);
    public static readonly CommandID KeyNudgeHeightIncrease = new(EditorGroup, 1228);
    public static readonly CommandID KeyNudgeWidthDecrease = new(EditorGroup, 1230);
    public static readonly CommandID KeyNudgeHeightDecrease = new(EditorGroup, 1229);
    public static readonly CommandID KeySelectNext = new(EditorGroup, 4);
    public static readonly CommandID KeySelectPrevious = new(EditorGroup, 5);
    public static readonly CommandID KeyTabOrderSelect = new(DesignerGroup, 16405);
    public static readonly CommandID EditLabel = new(StandardGroup, 338);
    public static readonly CommandID KeyHome = new(EditorGroup, 15);
    public static readonly CommandID KeyEnd = new(EditorGroup, 17);
    public static readonly CommandID KeyShiftHome = new(EditorGroup, 16);
    public static readonly CommandID KeyShiftEnd = new(EditorGroup, 18);
    public static readonly CommandID SetStatusText = new(DesignerGroup, 16387);
    public static readonly CommandID SetStatusRectangle = new(DesignerGroup, 16388);
}
