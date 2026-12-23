using System.Text.Json.Serialization;

namespace Secuvara.Application.Documents;

/// <summary>
/// What a mail or a report says, without how it looks. Every output is made from this, so there is
/// one place per format that has to deal with hostile text.
/// </summary>
/// <param name="Title">The first heading.</param>
/// <param name="Language">The language of the texts, such as "tr".</param>
/// <param name="Blocks">The content, from top to bottom.</param>
public sealed record Document(string Title, string Language, IReadOnlyList<Block> Blocks);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Heading), "heading")]
[JsonDerivedType(typeof(Paragraph), "paragraph")]
[JsonDerivedType(typeof(Bullets), "bullets")]
[JsonDerivedType(typeof(Table), "table")]
[JsonDerivedType(typeof(Link), "link")]
public abstract record Block;

public sealed record Heading(string Text) : Block;

public sealed record Paragraph(string Text, bool IsWarning = false) : Block;

public sealed record Bullets(IReadOnlyList<string> Items) : Block;

/// <param name="Headers">Empty when the first cell of every row names the second.</param>
/// <param name="Rows">Each as long as the headers.</param>
public sealed record Table(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows) : Block;

public sealed record Link(string Text, Uri Address) : Block;
