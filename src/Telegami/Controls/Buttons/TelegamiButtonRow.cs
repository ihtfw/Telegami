using System.Collections;

namespace Telegami.Controls.Buttons;

/// <summary>Holds the buttons in one keyboard row in display order.</summary>
public class TelegamiButtonRow : IEnumerable<TelegamiButton>
{
    private List<TelegamiButton> _buttons = new();

    /// <summary>Creates an empty keyboard row.</summary>
    public TelegamiButtonRow()
    {
    }

    /// <summary>Creates a row by copying the supplied buttons in enumeration order.</summary>
    public TelegamiButtonRow(IEnumerable<TelegamiButton> buttons)
    {
        _buttons = buttons.ToList();
    }

    /// <summary>Creates a row with the buttons in the supplied order.</summary>
    public TelegamiButtonRow(params TelegamiButton[] buttons)
    {
        _buttons = buttons.ToList();
    }
    
    /// <summary>Gets the button at the specified zero-based position.</summary>
    public TelegamiButton this[int index] => _buttons[index];

    /// <summary>Gets the number of buttons in the row.</summary>
    public int Count => _buttons.Count;

    /// <summary>Appends a new button to the row.</summary>
    /// <param name="text">The label shown on the button.</param>
    /// <param name="value">The callback value for an inline button.</param>
    /// <param name="url">An optional URL to open when the inline button is pressed.</param>
    public void Add(string text, string value, string? url = null)
    {
        Add(new TelegamiButton(text, value, url));
    }

    /// <summary>Appends the button to the end of the row.</summary>
    public void Add(TelegamiButton button)
    {
        _buttons.Add(button);
    }

    /// <summary>Appends a single button to the end of the row.</summary>
    public void AddRange(TelegamiButton button)
    {
        _buttons.Add(button);
    }

    /// <summary>Inserts a button at the specified zero-based position.</summary>
    public void Insert(int index, TelegamiButton button)
    {
        _buttons.Insert(index, button);
    }

    /// <summary>Checks whether any button matches the supplied text, ignoring case.</summary>
    /// <param name="text">The text to look for.</param>
    /// <param name="useText">Compare trimmed button labels when true, or callback values when false.</param>
    public bool Matches(string text, bool useText = true)
    {
        foreach (var b in _buttons)
        {
            if (useText && b.Text.Trim().Equals(text, StringComparison.InvariantCultureIgnoreCase))
            {
                return true;
            }

            if (!useText && b.Value.Equals(text, StringComparison.InvariantCultureIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Returns the button inside of the row which matches.
    /// </summary>
    /// <param name="text"></param>
    /// <param name="useText"></param>
    /// <returns></returns>
    public TelegamiButton? GetButtonMatch(string text, bool useText = true)
    {
        foreach (var b in _buttons)
        {
            if (useText && b.Text.Trim().Equals(text, StringComparison.InvariantCultureIgnoreCase))
            {
                return b;
            }

            if (!useText && b.Value.Equals(text, StringComparison.InvariantCultureIgnoreCase))
            {
                return b;
            }
        }

        return null;
    }

    /// <summary>Creates a row backed by the supplied list of buttons.</summary>
    public static implicit operator TelegamiButtonRow(List<TelegamiButton> buttons)
    {
        return new TelegamiButtonRow { _buttons = buttons };
    }

    /// <inheritdoc/>
    public IEnumerator<TelegamiButton> GetEnumerator()
    {
        return _buttons.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}