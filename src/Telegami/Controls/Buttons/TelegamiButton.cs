using Telegram.Bot.Types.ReplyMarkups;

namespace Telegami.Controls.Buttons;

/// <summary>Defines a button that can appear in an inline or reply keyboard.</summary>
public class TelegamiButton
{
    /// <summary>Creates a keyboard button with a label and a callback value or link.</summary>
    /// <param name="text">The label shown on the button.</param>
    /// <param name="value">The callback value for an inline button.</param>
    /// <param name="url">An optional URL to open when the inline button is pressed.</param>
    public TelegamiButton(string text, string value, string? url = null)
    {
        Text = text;
        Value = value;
        Url = url;
    }

    /// <summary>Gets the label displayed on the button.</summary>
    public string Text { get; }

    /// <summary>Gets the callback value used when the inline button has no URL.</summary>
    public string Value { get; }

    /// <summary>Gets the URL opened by the inline button, if one was supplied.</summary>
    public string? Url { get; }


    /// <summary>
    ///     Returns an inline Button
    /// </summary>
    /// <param name="buttons"></param>
    /// <returns></returns>
    public InlineKeyboardButton ToInlineButton(TelegamiButtons buttons)
    {
        var id = string.IsNullOrEmpty(buttons.Id) ? "" : buttons.Id + "_";
        if (Url == null)
        {
            return InlineKeyboardButton.WithCallbackData(Text, id + Value);
        }

        var ikb = new InlineKeyboardButton(Text)
        {
            //ikb.Text = this.Text;
            Url = Url
        };

        return ikb;
    }


    /// <summary>
    ///     Returns a KeyBoardButton
    /// </summary>
    /// <param name="buttons"></param>
    /// <returns></returns>
    public KeyboardButton ToKeyboardButton(TelegamiButtons buttons)
    {
        return new KeyboardButton(Text);
    }
}