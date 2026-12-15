using System.Text;
using System.Xml;

namespace NextORM.Edm;

/// <summary>
/// Writes a resolved model as an OData 4.0 CSDL document directly through an
/// <see cref="XmlWriter"/>: the <c>&lt;edmx:Edmx&gt;</c> envelope, one schema with enum types,
/// entity types and the entity container. No document tree and no intermediate byte/string
/// copies are built: elements and attributes stream straight to the caller's destination.
/// The overloads that create destination writers leave them <c>CloseOutput=false</c> —
/// the caller's <see cref="Stream"/>/<see cref="TextWriter"/> stays open and remains theirs
/// to dispose. Output created here is UTF-8 without a BOM, with CRLF line endings and
/// two-space indentation, and is a pure function of the resolved model.
/// </summary>
internal static class EdmMetadataWriter
{
    private const string EdmxNs = "http://docs.oasis-open.org/odata/ns/edmx";
    private const string EdmNs = "http://docs.oasis-open.org/odata/ns/edm";

    public static string WriteToString(string namespaceName, string containerName, EdmModelResolver.ResolvedModel model)
    {
        using var textWriter = new Utf8StringWriter();
        using var writer = XmlWriter.Create(textWriter, CreateSettings(closeOutput: false));
        Write(writer, namespaceName, containerName, model);
        return textWriter.ToString();
    }

    public static void Write(Stream destination, string namespaceName, string containerName, EdmModelResolver.ResolvedModel model)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
            throw new ArgumentException("The destination stream is not writable.", nameof(destination));

        using var writer = XmlWriter.Create(destination, CreateSettings(closeOutput: false));
        Write(writer, namespaceName, containerName, model);
    }

    public static void Write(TextWriter destination, string namespaceName, string containerName, EdmModelResolver.ResolvedModel model)
    {
        ArgumentNullException.ThrowIfNull(destination);

        using var writer = XmlWriter.Create(destination, CreateSettings(closeOutput: false));
        Write(writer, namespaceName, containerName, model);
    }

    public static void Write(XmlWriter writer, string namespaceName, string containerName, EdmModelResolver.ResolvedModel model)
    {
        ArgumentNullException.ThrowIfNull(writer);
        WriteDocument(writer, namespaceName, containerName, model);
        writer.Flush();
    }

    private static XmlWriterSettings CreateSettings(bool closeOutput) => new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        CloseOutput = closeOutput,
        Indent = true,
        IndentChars = "  ",
        OmitXmlDeclaration = false,
        NewLineChars = "\r\n",
        NewLineHandling = NewLineHandling.Replace,
    };

    private static void WriteDocument(XmlWriter writer, string namespaceName, string containerName, EdmModelResolver.ResolvedModel model)
    {
        writer.WriteStartDocument();
        writer.WriteStartElement("edmx", "Edmx", EdmxNs);
        writer.WriteAttributeString("Version", "4.0");
        writer.WriteStartElement("edmx", "DataServices", EdmxNs);
        writer.WriteStartElement("Schema", EdmNs);
        writer.WriteAttributeString("Namespace", namespaceName);

        foreach (var enumPlan in model.Enums)
        {
            writer.WriteStartElement("EnumType", EdmNs);
            writer.WriteAttributeString("Name", enumPlan.Name);
            if (enumPlan.IsFlags)
                writer.WriteAttributeString("IsFlags", "true");
            writer.WriteAttributeString("UnderlyingType", enumPlan.UnderlyingType);
            foreach (var member in enumPlan.Members)
            {
                writer.WriteStartElement("Member", EdmNs);
                writer.WriteAttributeString("Name", member.Name);
                writer.WriteStartAttribute("Value");
                writer.WriteValue(member.Value);
                writer.WriteEndAttribute();
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
        }

        foreach (var entity in model.Entities)
        {
            writer.WriteStartElement("EntityType", EdmNs);
            writer.WriteAttributeString("Name", entity.Name);

            var hasKey = false;
            foreach (var property in entity.Properties)
            {
                if (property.IsKey)
                {
                    hasKey = true;
                    break;
                }
            }
            if (hasKey)
            {
                writer.WriteStartElement("Key", EdmNs);
                foreach (var property in entity.Properties)
                {
                    if (!property.IsKey)
                        continue;
                    writer.WriteStartElement("PropertyRef", EdmNs);
                    writer.WriteAttributeString("Name", property.Name);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }

            foreach (var property in entity.Properties)
            {
                writer.WriteStartElement("Property", EdmNs);
                writer.WriteAttributeString("Name", property.Name);
                writer.WriteAttributeString("Type", property.Type);
                writer.WriteAttributeString("Nullable", property.Nullable ? "true" : "false");
                if (property.Precision is { } precision)
                {
                    writer.WriteStartAttribute("Precision");
                    writer.WriteValue(precision);
                    writer.WriteEndAttribute();
                }
                if (property.Scale is { } scale)
                {
                    writer.WriteStartAttribute("Scale");
                    writer.WriteValue(scale);
                    writer.WriteEndAttribute();
                }
                writer.WriteEndElement();
            }

            foreach (var navigation in entity.Navigations)
            {
                writer.WriteStartElement("NavigationProperty", EdmNs);
                writer.WriteAttributeString("Name", navigation.Name);
                writer.WriteAttributeString("Type", navigation.Type);
                writer.WriteAttributeString("Nullable", navigation.Nullable ? "true" : "false");
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        writer.WriteStartElement("EntityContainer", EdmNs);
        writer.WriteAttributeString("Name", containerName);
        foreach (var entity in model.Entities)
        {
            // Keyless entity types (EntitySetName is null) get no entity set: an OData
            // entity set requires a keyed type, and no key is invented.
            if (entity.EntitySetName is null)
                continue;
            writer.WriteStartElement("EntitySet", EdmNs);
            writer.WriteAttributeString("Name", entity.EntitySetName);
            writer.WriteStartAttribute("EntityType");
            writer.WriteString(namespaceName);
            writer.WriteString(".");
            writer.WriteString(entity.Name);
            writer.WriteEndAttribute();
            writer.WriteEndElement();
        }
        writer.WriteEndElement();

        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndDocument();
    }

    // A StringWriter whose Encoding reports UTF-8 (no BOM), so the declaration emitted into
    // the string matches the byte-stream output instead of StringWriter's default UTF-16.
    private sealed class Utf8StringWriter : StringWriter
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public override Encoding Encoding => Utf8NoBom;
    }
}
