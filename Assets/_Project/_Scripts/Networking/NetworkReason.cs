using System;

namespace Project.Assets._Project._Scripts.Networking
{
    // Why the host turned a client away or disconnected it; sent as a code so each player reads it in their own language
    public enum NetworkReason
    {
        None,
        LobbyFull,
        RoundStarting,
        Kicked,
        KickedRejoin,
        MapMissing,
        MapDifferent,
        MapBroken,
        MapTimedOut
    }

    // The text form of a NetworkReason that travels as Netcode's disconnect or approval reason: "#reason:<Name>" plus "|<argument>".
    // The argument is untranslated text, such as a bundle map's title.
    public static class NetworkReasonCodec
    {
        private const string Prefix = "#reason:";
        private const char ArgumentSeparator = '|';

        public static string Encode(NetworkReason reason, string argument = null) =>
            argument == null ? $"{Prefix}{reason}" : $"{Prefix}{reason}{ArgumentSeparator}{argument}";

        // false for any text that isn't an encoded reason, e.g. one Netcode wrote itself
        public static bool TryDecode(string text, out NetworkReason reason, out string argument)
        {
            reason = NetworkReason.None;
            argument = null;
            if (string.IsNullOrEmpty(text) || !text.StartsWith(Prefix, StringComparison.Ordinal)) return false;

            int separatorIndex = text.IndexOf(ArgumentSeparator, Prefix.Length);
            int nameEnd = separatorIndex < 0 ? text.Length : separatorIndex;
            var name = text.Substring(Prefix.Length, nameEnd - Prefix.Length);
            // Enum.TryParse also takes numbers, signs and spaces, which no host sends
            if (name.Length == 0 || !char.IsLetter(name[0]) || !Enum.TryParse(name, out reason) || !Enum.IsDefined(typeof(NetworkReason), reason) || reason == NetworkReason.None)
            {
                reason = NetworkReason.None;
                return false;
            }

            if (separatorIndex >= 0) argument = text.Substring(separatorIndex + 1);
            return true;
        }
    }
}
