namespace Engine.Core.Assets;

public readonly record struct AssetPath
{
    public AssetPath(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        Value = Normalize(value);
    }

    public string Value { get; }

    public bool IsValid =>
        !string.IsNullOrEmpty(Value);

    public override string ToString()
    {
        return Value ?? string.Empty;
    }

    private static string Normalize(string value)
    {
        if (value[0] is '/' or '\\')
        {
            throw new ArgumentException(
                "Asset path must be relative.",
                nameof(value));
        }

        var requiresNormalization = false;
        var segmentStart = 0;

        for (var i = 0; i <= value.Length; i++)
        {
            if (i < value.Length)
            {
                var character = value[i];

                if (character == ':' ||
                    char.IsControl(character))
                {
                    throw new ArgumentException(
                        "Asset path contains an invalid character.",
                        nameof(value));
                }

                if (character is not ('/' or '\\'))
                {
                    continue;
                }

                if (character == '\\')
                {
                    requiresNormalization = true;
                }
            }

            var segment = value.AsSpan(
                segmentStart,
                i - segmentStart);

            if (segment.SequenceEqual("..".AsSpan()))
            {
                throw new ArgumentException(
                    "Asset path must not contain parent segments.",
                    nameof(value));
            }

            if (segment.IsEmpty ||
                segment.SequenceEqual(".".AsSpan()))
            {
                requiresNormalization = true;
            }
            else if (segment.Trim().IsEmpty)
            {
                throw new ArgumentException(
                    "Asset path contains an empty name.",
                    nameof(value));
            }

            segmentStart = i + 1;
        }

        if (!requiresNormalization)
        {
            return value;
        }

        var segments = value
            .Replace('\\', '/')
            .Split(
                '/',
                StringSplitOptions.RemoveEmptyEntries);

        var normalized = string.Join(
            '/',
            segments.Where(
                static segment => segment != "."));

        ArgumentException.ThrowIfNullOrWhiteSpace(
            normalized,
            nameof(value));

        return normalized;
    }
}