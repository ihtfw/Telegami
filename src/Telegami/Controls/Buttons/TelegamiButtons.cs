using System.Collections;
using Telegram.Bot.Types.ReplyMarkups;

namespace Telegami.Controls.Buttons
{
    /// <summary>Organizes buttons into rows for Telegram inline and reply keyboards.</summary>
    public class TelegamiButtons : IEnumerable<TelegamiButtonRow>
    {
        /// <summary>Gets the prefix added to inline callback values, followed by an underscore, when nonempty.</summary>
        public string Id { get; }

        private readonly List<TelegamiButtonRow> _rows = new();

        /// <summary>Creates an empty keyboard with an optional callback prefix.</summary>
        public TelegamiButtons(string id = "")
        {
            Id = id;
        }

        /// <summary>Creates a keyboard from the supplied rows in display order.</summary>
        public TelegamiButtons(IEnumerable<TelegamiButtonRow> rows) : this("", rows)
        {

        }

        /// <summary>Creates a keyboard with the supplied callback prefix and rows.</summary>
        public TelegamiButtons(string id, IEnumerable<TelegamiButtonRow> rows)
        {
            Id = id;
            _rows = rows.ToList();
        }

        /// <summary>
        ///     Contains the number of rows.
        /// </summary>
        public int Rows => _rows.Count;

        /// <summary>
        ///     Contains the highest number of columns in a row.
        /// </summary>
        public int Cols
        {
            get { return _rows.Select(a => a.Count).OrderByDescending(a => a).FirstOrDefault(); }
        }
        
        /// <summary>Gets the row at the specified zero-based position.</summary>
        public TelegamiButtonRow this[int row] => _rows[row];

        /// <summary>Gets the total number of buttons across all rows.</summary>
        public int Count
        {
            get
            {
                if (_rows.Count == 0)
                {
                    return 0;
                }

                return _rows.Sum(x => x.Count);
            }
        }

        /// <summary>Appends one row of labeled callback buttons if any buttons are supplied.</summary>
        /// <param name="rowButtons">The button labels and callback values, in display order.</param>
        /// <returns>This keyboard.</returns>
        public TelegamiButtons Add(params (string text, string value)[] rowButtons)
        {
            if (rowButtons.Length == 0)
            {
                return this;
            }

            var row = new TelegamiButtonRow();
            foreach (var (text, value) in rowButtons)
            {
                row.Add(new TelegamiButton(text, value));
            }
            _rows.Add(row);
            return this;
        }

        /// <summary>Appends one row of callback or URL buttons if any buttons are supplied.</summary>
        /// <param name="rowButtons">The button labels, callback values, and optional URLs, in display order.</param>
        /// <returns>This keyboard.</returns>
        public TelegamiButtons Add(params (string text, string value, string? url)[] rowButtons)
        {
            if (rowButtons.Length == 0)
            {
                return this;
            }

            var row = new TelegamiButtonRow();
            foreach (var (text, value, url) in rowButtons)
            {
                row.Add(new TelegamiButton(text, value, url));
            }
            _rows.Add(row);
            return this;
        }

        /// <summary>Appends a new row containing one button.</summary>
        /// <param name="text">The label shown on the button.</param>
        /// <param name="value">The callback value for an inline button.</param>
        /// <param name="url">An optional URL to open when the inline button is pressed.</param>
        /// <returns>This keyboard.</returns>
        public TelegamiButtons Add(string text, string value, string? url = null)
        {
            return Add(new TelegamiButtonRow(new TelegamiButton(text, value, url)));
        }
        /// <summary>Appends the button in a new row of its own.</summary>
        /// <returns>This keyboard.</returns>
        public TelegamiButtons Add(TelegamiButton button)
        {
            _rows.Add(new TelegamiButtonRow(button));

            return this;
        }

        /// <summary>Appends the supplied row to the keyboard.</summary>
        /// <returns>This keyboard.</returns>
        public TelegamiButtons Add(TelegamiButtonRow row)
        {
            _rows.Add(row);

            return this;
        }

        /// <summary>Appends the supplied rows in enumeration order.</summary>
        /// <returns>This keyboard.</returns>
        public TelegamiButtons AddRange(IEnumerable<TelegamiButtonRow> rows)
        {
            _rows.AddRange(rows);

            return this;
        }

        /// <summary>Inserts a row at the specified zero-based position.</summary>
        public void Insert(int index, TelegamiButtonRow row)
        {
            _rows.Insert(index, row);
        }

        /// <summary>
        /// Buttons that are shown in chat with message
        /// </summary>
        /// <returns></returns>
        public InlineKeyboardButton[][] ToInlineButtons()
        {
            var array = _rows
                .Select(a => a.Select(b => b.ToInlineButton(this)).ToArray())
                .ToArray();

            return array;
        }

        /// <summary>
        /// Buttons that are global for chat, so be careful with them
        /// </summary>
        /// <returns></returns>
        public KeyboardButton[][] ToReplyButtons()
        {
            var ikb = _rows
                .Select(a => a.Select(b => b.ToKeyboardButton(this)).ToArray())
                .ToArray();

            return ikb;
        }

        /// <inheritdoc/>
        public IEnumerator<TelegamiButtonRow> GetEnumerator()
        {
            return _rows.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
