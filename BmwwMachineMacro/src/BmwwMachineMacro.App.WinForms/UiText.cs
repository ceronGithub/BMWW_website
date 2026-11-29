namespace BmwwMachineMacro.App.WinForms
{
    /// <summary>
    /// All text the user can see, in one place.
    /// Messages for the Settings screen come from spec A1, section 9.
    /// </summary>
    internal static class UiText
    {
        public const string AppTitle = "BMWW Machine Macro";
        public const string StatusStopped = "Status: Stopped";
        public const string PlaceholderTabMessage = "This screen is not built yet.";
        public const string UnexpectedErrorTitle = "Something went wrong";
        public const string UnexpectedErrorMessage =
            "Something unexpected happened. The details were saved in the log.\r\n"
            + "Try again, or restart the app.";

        /// <summary>Sheet names in spec order (sheets 1 to 7).</summary>
        public static readonly string[] TabTitles =
        {
            "Settings",
            "Lot Tracking",
            "Dashboard",
            "Hold Lots",
            "Master",
            "Calibration",
            "File Search"
        };
    }
}
