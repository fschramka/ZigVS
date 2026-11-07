namespace ZigVS.CoreCompatibility.Processes
{
    using System.Text;

    /// <summary>Builds Windows command lines.</summary>
    internal static class CommandLine
    {
        static readonly char[] s_CharactersThatNeedQuotes = { ' ', '\t', '\n', '\v', '"' };

        /// <summary>
        /// Quotes <paramref name="argument"/> so that the started program receives it unchanged as one
        /// argument (CommandLineToArgvW / C runtime rules: backslashes are literal unless they precede a
        /// quote, so those are doubled).
        /// </summary>
        internal static string Quote(string argument)
        {
            if (argument.Length > 0 && argument.IndexOfAny(s_CharactersThatNeedQuotes) < 0)
            {
                return argument;
            }

            var quoted = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char c in argument)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (c == '"')
                {
                    quoted.Append('\\', backslashes * 2 + 1);
                }
                else
                {
                    quoted.Append('\\', backslashes);
                }

                quoted.Append(c);
                backslashes = 0;
            }

            quoted.Append('\\', backslashes * 2);
            quoted.Append('"');
            return quoted.ToString();
        }
    }
}
