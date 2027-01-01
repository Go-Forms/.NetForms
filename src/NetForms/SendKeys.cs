using System;
using System.Collections.Generic;
using System.Globalization;
using NetForms.Platform;

namespace System.Windows.Forms;

/// <summary>
/// Sends keystrokes to the active NetForms window through its normal input pipeline.
/// No system-wide input injection or dependency on a desktop session is required.
/// </summary>
public class SendKeys
{
    private SendKeys() { }

    private enum ActionKind { Press, Down, Up }
    private readonly record struct Stroke(Keys Code, InputModifiers Modifiers, char Character = '\0',
        int Count = 1, ActionKind Action = ActionKind.Press);
    private static readonly Queue<List<Stroke>> s_pending = new();

    public static void Send(string keys)
    {
        if (string.IsNullOrEmpty(keys)) return;
        if (!Application.MessageLoop)
            throw new InvalidOperationException("Send requires an active message loop. Use SendWait for synchronous input.");
        Enqueue(keys);
        Application.Post(() => Application.Dispatch(Drain));
    }

    public static void SendWait(string keys)
    {
        if (string.IsNullOrEmpty(keys)) return;
        Enqueue(keys);
        Flush();
    }

    private static void Enqueue(string keys)
    {
        // Validate the entire sequence before delivering any input, including a modifier key.
        var sequence = Parse(keys);
        lock (s_pending) s_pending.Enqueue(sequence);
    }

    public static void Flush()
    {
        if (!Application.IsUIThread && Form.ActiveForm is { } form) form.Invoke(Drain);
        else Drain();
    }

    private static void Drain()
    {
        while (true)
        {
            List<Stroke>? sequence;
            lock (s_pending)
                if (!s_pending.TryDequeue(out sequence)) return;
            var previous = Control.ModifierKeys;
            try
            {
                foreach (var stroke in sequence)
                {
                    for (int i = 0; i < stroke.Count; i++)
                    {
                        // A dialog, shortcut or activation handler may have changed the active window.
                        if (Form.ActiveForm is not { IsWindowCreated: true, Enabled: true, Visible: true } target) break;
                        target.DeliverKey(stroke.Code, stroke.Modifiers, stroke.Character,
                            down: stroke.Action != ActionKind.Up, up: stroke.Action != ActionKind.Down);
                    }
                }
            }
            finally { Form.RestoreInputModifiers(previous); }
        }
    }

    private static List<Stroke> Parse(string keys)
    {
        var result = new List<Stroke>();
        var held = InputModifiers.None;
        var grouped = InputModifiers.None;
        Span<InputModifiers> parents = stackalloc InputModifiers[3];
        int depth = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            switch (keys[i])
            {
                case '+': Hold(InputModifiers.Shift, Keys.ShiftKey); break;
                case '^': Hold(InputModifiers.Control, Keys.ControlKey); break;
                case '%': Hold(InputModifiers.Alt, Keys.Menu); break;
                case '(':
                    if (depth == parents.Length) throw InvalidSequence();
                    parents[depth++] = grouped;
                    grouped = held;
                    break;
                case ')':
                    if (depth == 0) throw InvalidSequence();
                    grouped = parents[--depth];
                    Release();
                    break;
                case '}':
                    throw InvalidSequence();
                default:
                    var stroke = keys[i] switch
                    {
                        '{' => BracedKey(keys, ref i, held),
                        '~' => new Stroke(Keys.Return, held, '\r'),
                        _ => Character(keys[i], held),
                    };
                    if ((stroke.Modifiers & InputModifiers.Shift) != 0 && (held & InputModifiers.Shift) == 0)
                        Hold(InputModifiers.Shift, Keys.ShiftKey);
                    result.Add(stroke);
                    Release();
                    break;
            }
        }
        if (depth != 0) throw InvalidSequence();
        Release();
        return result;

        void Hold(InputModifiers modifier, Keys code)
        {
            if ((held & modifier) != 0) throw InvalidSequence();
            held |= modifier;
            result.Add(new Stroke(code, held, Action: ActionKind.Down));
        }

        void Release()
        {
            Lift(InputModifiers.Shift, Keys.ShiftKey);
            Lift(InputModifiers.Control, Keys.ControlKey);
            Lift(InputModifiers.Alt, Keys.Menu);
        }

        void Lift(InputModifiers modifier, Keys code)
        {
            if (((held & ~grouped) & modifier) == 0) return;
            held &= ~modifier;
            result.Add(new Stroke(code, held, Action: ActionKind.Up));
        }
    }

    private static ArgumentException InvalidSequence() => new("Invalid key sequence.");

    private static Stroke BracedKey(string keys, ref int index, InputModifiers modifiers)
    {
        int start = index + 1;
        if (start == keys.Length) throw InvalidSequence();
        // {}} and {} 3} use a literal closing brace as the key.
        int end = keys.IndexOf('}', start + 1);
        if (end < 0) throw InvalidSequence();
        var token = keys.AsSpan(start, end - start);
        index = end;
        int split = 0;
        while (split < token.Length && !char.IsWhiteSpace(token[split])) split++;
        if (split == 0) throw InvalidSequence();
        var repeats = token[split..].TrimStart();
        int count = 1;
        if (!repeats.IsEmpty)
        {
            foreach (char c in repeats)
                if (!char.IsAsciiDigit(c)) throw InvalidSequence();
            count = int.Parse(repeats, NumberStyles.None, CultureInfo.InvariantCulture);
        }

        string name = token[..split].ToString();
        if (name.Length == 1 && name[0] != '+')
            return Character(name[0], modifiers) with { Count = count };
        Keys key = name.ToUpperInvariant() switch
        {
            "ENTER" => Keys.Return, "TAB" => Keys.Tab, "ESC" or "ESCAPE" => Keys.Escape,
            "HOME" => Keys.Home, "END" => Keys.End, "LEFT" => Keys.Left, "RIGHT" => Keys.Right,
            "UP" => Keys.Up, "DOWN" => Keys.Down, "PGUP" => Keys.PageUp, "PGDN" => Keys.PageDown,
            "NUMLOCK" => Keys.NumLock, "SCROLLLOCK" => Keys.Scroll, "PRTSC" => Keys.PrintScreen,
            "BREAK" => Keys.Cancel, "BACKSPACE" or "BKSP" or "BS" => Keys.Back,
            "CLEAR" => Keys.Clear, "CAPSLOCK" => Keys.CapsLock,
            "INS" or "INSERT" => Keys.Insert, "DEL" or "DELETE" => Keys.Delete, "HELP" => Keys.Help,
            "MULTIPLY" => Keys.Multiply, "+" or "ADD" => Keys.Add,
            "SUBTRACT" => Keys.Subtract, "DIVIDE" => Keys.Divide,
            var f when f[0] == 'F' && f.Length is 2 or 3 && f[1] != '0' &&
                int.TryParse(f.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int n)
                && n is >= 1 and <= 16 => Keys.F1 + (n - 1),
            _ => throw InvalidSequence()
        };
        char character = key switch
        {
            Keys.Add => '+', Keys.Multiply => '*', Keys.Subtract => '-', Keys.Divide => '/',
            Keys.Return => '\r', Keys.Tab => '\t', Keys.Back => '\b', Keys.Escape => '\x1b', _ => '\0'
        };
        return new Stroke(key, modifiers, character, count);
    }

    private static Stroke Character(char ch, InputModifiers modifiers)
    {
        bool shift = (modifiers & InputModifiers.Shift) != 0;
        if (char.IsAsciiLetter(ch))
        {
            var code = (Keys)char.ToUpperInvariant(ch);
            if (char.IsAsciiLetterUpper(ch) && modifiers == InputModifiers.None) modifiers |= InputModifiers.Shift;
            return new Stroke(code, modifiers, shift ? char.ToUpperInvariant(ch) : ch);
        }

        // Stable key codes on every host, even if its native keyboard layout is different.
        const string plain = "0123456789\u0060-=[]\\;',./";
        const string upper = ")!@#$%^&*(~_+{}|:\"<>?";
        ReadOnlySpan<Keys> codes =
        [
            Keys.D0, Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9,
            Keys.Oemtilde, Keys.OemMinus, Keys.Oemplus, Keys.OemOpenBrackets, Keys.OemCloseBrackets,
            Keys.OemPipe, Keys.OemSemicolon, Keys.OemQuotes, Keys.Oemcomma, Keys.OemPeriod, Keys.OemQuestion
        ];
        int index = plain.IndexOf(ch);
        if (index >= 0) return new Stroke(codes[index], modifiers, shift ? upper[index] : ch);
        index = upper.IndexOf(ch);
        if (index >= 0) return new Stroke(codes[index], modifiers | InputModifiers.Shift, ch);

        var key = ch switch
        {
            '\t' => Keys.Tab, '\r' or '\n' => Keys.Return, '\b' => Keys.Back,
            '\x1b' => Keys.Escape, ' ' => Keys.Space, _ => Keys.Packet
        };
        return new Stroke(key, modifiers, shift ? char.ToUpperInvariant(ch) : ch);
    }
}

public partial class Form
{
    internal static void RestoreInputModifiers(Keys modifiers) => s_modifiers = ActiveForm == null ? Keys.None : modifiers;

    internal void DeliverKey(Keys key, InputModifiers modifiers, char ch, bool down, bool up)
    {
        if (down && !HandleKeyDown((int)key, modifiers) && ch != '\0' &&
            (modifiers & (InputModifiers.Alt | InputModifiers.Control)) == 0 && ActiveForm == this)
            HandleTextInput(ch.ToString());
        if (up && ActiveForm is { } target) target.HandleKeyUp((int)key, modifiers);
    }
}
