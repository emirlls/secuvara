namespace Secuvara.Sensor.Parsing;

/// <summary>Reads the lines of one file, from its beginning to its end.</summary>
internal interface IWebLogParser
{
    /// <summary>Whether lines can only be understood after an earlier line announced their format.</summary>
    bool NeedsHeader { get; }

    /// <summary>Returns whether the line describes the file instead of a request.</summary>
    bool ReadHeader(string line);

    /// <summary>Returns null when the line is not a request in the expected format.</summary>
    CollectedEvent? Parse(string line, string sourceRef);
}
