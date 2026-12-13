using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Captura.FFmpeg
{
    public static class FFmpegParameterParser
    {
        static readonly Regex OptionLine = new Regex(
            @"^\s+(?<name>-[\w.\-]+)\s+(?<type><[^>]+>)\s+(?<flags>\S{11})?\s*(?<desc>.*)$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        static readonly Regex ValueLine = new Regex(
            @"^\s{3,}(?<name>\S+)\s+(?<value>-?\d+|0x[0-9a-fA-F]+)\s+(?<flags>\S{11})?\s*(?<desc>.*)$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        public static bool HasAvOptionsBlock(string text)
        {
            return !string.IsNullOrEmpty(text)
                && text.IndexOf("AVOptions", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static List<EncoderParameter> ParseAvOptions(string text)
        {
            var parameters = new List<EncoderParameter>();

            if (string.IsNullOrEmpty(text))
                return parameters;

            var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            var inBlock = false;
            EncoderParameter current = null;

            foreach (var line in lines)
            {
                if (inBlock && line.Length > 0 && !char.IsWhiteSpace(line[0]))
                    break;

                if (!inBlock)
                {
                    if (line.IndexOf("AVOptions", StringComparison.OrdinalIgnoreCase) >= 0)
                        inBlock = true;

                    continue;
                }

                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var optionMatch = OptionLine.Match(line);

                if (optionMatch.Success)
                {
                    current = new EncoderParameter
                    {
                        Name = optionMatch.Groups["name"].Value.Trim(),
                        Type = optionMatch.Groups["type"].Value.Trim(),
                        Flags = optionMatch.Groups["flags"].Success ? optionMatch.Groups["flags"].Value.Trim() : string.Empty,
                        Description = optionMatch.Groups["desc"].Value.Trim()
                    };

                    parameters.Add(current);
                    continue;
                }

                var valueMatch = ValueLine.Match(line);

                if (valueMatch.Success && current != null)
                {
                    current.Values.Add(new EncoderParameterValue
                    {
                        Name = valueMatch.Groups["name"].Value.Trim(),
                        Value = valueMatch.Groups["value"].Value.Trim(),
                        Flags = valueMatch.Groups["flags"].Success ? valueMatch.Groups["flags"].Value.Trim() : string.Empty,
                        Description = valueMatch.Groups["desc"].Value.Trim()
                    });

                    continue;
                }

                if (current != null)
                {
                    var extra = line.Trim();

                    if (!string.IsNullOrEmpty(extra))
                    {
                        current.Description = string.IsNullOrEmpty(current.Description)
                            ? extra
                            : current.Description + " " + extra;
                    }
                }
            }

            return parameters;
        }
    }
}
