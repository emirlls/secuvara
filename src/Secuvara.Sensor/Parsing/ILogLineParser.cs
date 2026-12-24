namespace Secuvara.Sensor.Parsing;

/// <summary>Reads the lines of one file, from its beginning to its end.</summary>
internal interface ILogLineParser
{
    /// <summary>Whether lines can only be understood after an earlier line announced their format.</summary>
    bool NeedsHeader { get; }

    /// <summary>Returns whether the line describes the file instead of an event.</summary>
    bool ReadHeader(string line);

    /// <summary>Returns null when the line is of no interest or not in the expected format.</summary>
    CollectedEvent? Parse(string line, string sourceRef);

    /// <summary>Differs from <see cref="Parse"/> when one line can stand for several events.</summary>
    IReadOnlyList<CollectedEvent> ParseAll(string line, string sourceRef) =>
        Parse(line, sourceRef) is { } collected ? [collected] : [];

    /// <summary>Whether a line for which there is no event is at least in the expected format.</summary>
    bool IsIrrelevant(string line) => false;
}
