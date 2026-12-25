namespace Secuvara.Sensor.Sources;

/// <summary>Files in which a new line is remarkable.</summary>
/// <param name="EventType">What it means when one is added.</param>
/// <param name="FindFiles">Where to look. Asked every time, because accounts come and go.</param>
/// <param name="Examine">Returns null for lines that are of no interest.</param>
internal sealed record LineWatch(
    string EventType, Func<IEnumerable<string>> FindFiles, Func<string, RemarkableLine?> Examine);

/// <param name="Identity">What makes it the same line, even if the rest of it changes.</param>
/// <param name="Text">What to show of it.</param>
internal sealed record RemarkableLine(string Identity, string Text);
