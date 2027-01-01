using System.Globalization;
using System.Reflection;

namespace System.Windows.Forms.Design;

public enum ThemedScrollbarMode { All = 1, None, OnlyTopLevel }

public struct ThemedScrollbarWindow
{
    public IntPtr Handle;
    public ThemedScrollbarMode Mode;
}

public interface IContainsThemedScrollbarWindows
{
    IEnumerable ThemedScrollbarWindows();
}

public abstract class MaskDescriptor
{
    public abstract string Mask { get; }
    public abstract string Name { get; }
    public abstract string Sample { get; }
    public abstract Type? ValidatingType { get; }
    public virtual CultureInfo Culture => CultureInfo.CurrentCulture;

    public static bool IsValidMaskDescriptor(MaskDescriptor? maskDescriptor) =>
        IsValidMaskDescriptor(maskDescriptor, out _);

    public static bool IsValidMaskDescriptor(MaskDescriptor? maskDescriptor, out string validationErrorDescription)
    {
        bool ru = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
        validationErrorDescription = string.Empty;
        if (maskDescriptor == null)
        {
            validationErrorDescription = ru ? "Не указана маска." : "A mask descriptor is required.";
            return false;
        }
        if (string.IsNullOrEmpty(maskDescriptor.Name) || string.IsNullOrEmpty(maskDescriptor.Mask) || string.IsNullOrEmpty(maskDescriptor.Sample))
        {
            validationErrorDescription = ru ? "Заполните имя, маску и пример." : "The name, mask and sample are required.";
            return false;
        }
        try
        {
            var provider = new MaskedTextProvider(maskDescriptor.Mask, maskDescriptor.Culture);
            if (!provider.Set(maskDescriptor.Sample, out int position, out var hint))
            {
                validationErrorDescription = ru ? $"Символ в позиции {position} не подходит к маске." :
                    $"The sample does not fit the mask at position {position} ({hint}).";
                return false;
            }
            if (maskDescriptor.ValidatingType is not { } type) return true;
            if (!provider.MaskCompleted)
            {
                validationErrorDescription = ru ? "Пример не заполняет все обязательные позиции." : "The sample leaves required positions empty.";
                return false;
            }
            string text = provider.ToString(false, true);
            object? parsed = type.GetMethod("Parse", [typeof(string), typeof(IFormatProvider)]) is MethodInfo parse
                ? parse.Invoke(null, [text, maskDescriptor.Culture])
                : type.GetMethod("Parse", [typeof(string)])?.Invoke(null, [text]);
            if (parsed != null) return true;
            validationErrorDescription = ru ? $"Не удалось получить значение типа {type.Name}." : $"Cannot parse the sample as {type.Name}.";
            return false;
        }
        catch (Exception ex) when (ex is ArgumentException or TargetInvocationException or FormatException)
        {
            validationErrorDescription = (ex.InnerException ?? ex).Message;
            return false;
        }
    }

    public override bool Equals(object? maskDescriptor) =>
        maskDescriptor is MaskDescriptor other && Mask == other.Mask && ValidatingType == other.ValidatingType;
    public override int GetHashCode() => HashCode.Combine(Mask, ValidatingType);
    public override string ToString() => $"{GetType().Name}<Name={Name}, Mask={Mask}, ValidatingType={ValidatingType?.FullName ?? "null"}";
}
