namespace Telegami.Controls.DatePicker
{
    /// <summary>Stores the date selected so far and the position of the year picker.</summary>
    [Obsolete("Warning! Proof of concept. Can be removed or changed in any way")]
    public class DatePickerWizardSceneState
    {
        /// <summary>Gets or sets the selected year.</summary>
        public int? Year { get; set; }

        /// <summary>Gets or sets the offset in years from the current year used to display a page of choices.</summary>
        public int YearOffset { get; set; }
        /// <summary>Gets or sets the selected month, from 1 to 12.</summary>
        public int? Month { get; set; }
        /// <summary>Gets or sets the selected day of the month.</summary>
        public int? Day { get; set; }
    }
}
