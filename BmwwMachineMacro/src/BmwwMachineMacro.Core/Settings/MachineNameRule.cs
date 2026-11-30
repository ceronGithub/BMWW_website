namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// The rule for the machine name. The name goes into folder names, file names,
    /// and settings.ini, which the BAT files read, so only letters (A to Z),
    /// numbers, "_", "-" and "." are allowed (the same set as BAT user input).
    /// </summary>
    public static class MachineNameRule
    {
        /// <summary>Checks a machine name.</summary>
        /// <param name="name">The name, already trimmed.</param>
        /// <returns>True when the name is not blank, has only allowed characters, and does not end with a dot.</returns>
        public static bool IsValid(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            foreach (char character in name)
            {
                if (!IsAllowed(character))
                {
                    return false;
                }
            }

            return name[name.Length - 1] != '.';
        }

        private static bool IsAllowed(char character)
        {
            bool isLetter = (character >= 'A' && character <= 'Z') || (character >= 'a' && character <= 'z');
            bool isDigit = character >= '0' && character <= '9';
            return isLetter || isDigit || character == '_' || character == '-' || character == '.';
        }
    }
}
