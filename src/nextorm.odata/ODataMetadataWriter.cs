using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace NextORM.OData;

/// <summary>
/// Writes a resolved model as an OData 4.0 CSDL document: the
/// <c>&lt;edmx:Edmx&gt;</c> envelope, one schema with enum types, entity types and the entity
/// container. Output is UTF-8 with CRLF line endings and two-space indentation, and is a pure
/// function of the resolved model.
/// </summary>
internal static class ODataMetadataWriter
{
    private static readonly XNamespace EdmxNs = "http://docs.oasis-open.org/odata/ns/edmx";
    private static readonly XNamespace EdmNs = "http://docs.oasis-open.org/odata/ns/edm";

    public static string Write(string namespaceName, string containerName, ODataModelResolver.ResolvedModel model)
    {
        var schema = new XElement(EdmNs + "Schema", new XAttribute("Namespace", namespaceName));

        foreach (var enumPlan in model.Enums)
        {
            var enumElement = new XElement(EdmNs + "EnumType", new XAttribute("Name", enumPlan.Name));
            if (enumPlan.IsFlags)
                enumElement.Add(new XAttribute("IsFlags", "true"));
            foreach (var member in enumPlan.Members)
            {
                enumElement.Add(new XElement(EdmNs + "Member",
                    new XAttribute("Name", member.Name),
                    new XAttribute("Value", member.Value.ToString(CultureInfo.InvariantCulture))));
            }

            schema.Add(enumElement);
        }

        foreach (var entity in model.Entities)
        {
            var entityElement = new XElement(EdmNs + "EntityType", new XAttribute("Name", entity.Name));

            var keys = entity.Properties.Where(p => p.IsKey).ToList();
            if (keys.Count > 0)
            {
                var keyElement = new XElement(EdmNs + "Key");
                foreach (var key in keys)
                    keyElement.Add(new XElement(EdmNs + "PropertyRef", new XAttribute("Name", key.Name)));
                entityElement.Add(keyElement);
            }

            foreach (var property in entity.Properties)
            {
                var propertyElement = new XElement(EdmNs + "Property",
                    new XAttribute("Name", property.Name),
                    new XAttribute("Type", property.Type),
                    new XAttribute("Nullable", property.Nullable ? "true" : "false"));
                if (property.Precision is { } precision)
                    propertyElement.Add(new XAttribute("Precision", precision.ToString(CultureInfo.InvariantCulture)));
                if (property.Scale is { } scale)
                    propertyElement.Add(new XAttribute("Scale", scale.ToString(CultureInfo.InvariantCulture)));
                entityElement.Add(propertyElement);
            }

            foreach (var navigation in entity.Navigations)
            {
                entityElement.Add(new XElement(EdmNs + "NavigationProperty",
                    new XAttribute("Name", navigation.Name),
                    new XAttribute("Type", navigation.Type),
                    new XAttribute("Nullable", navigation.Nullable ? "true" : "false")));
            }

            schema.Add(entityElement);
        }

        var container = new XElement(EdmNs + "EntityContainer", new XAttribute("Name", containerName));
        foreach (var entity in model.Entities)
        {
            // Keyless entity types (EntitySetName is null) get no entity set: an OData
            // entity set requires a keyed type, and no key is invented.
            if (entity.EntitySetName is null)
                continue;
            container.Add(new XElement(EdmNs + "EntitySet",
                new XAttribute("Name", entity.EntitySetName),
                new XAttribute("EntityType", namespaceName + "." + entity.Name)));
        }

        schema.Add(container);

        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(EdmxNs + "Edmx",
                new XAttribute("Version", "4.0"),
                new XAttribute(XNamespace.Xmlns + "edmx", EdmxNs.ToString()),
                new XElement(EdmxNs + "DataServices", schema)));

        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\r\n",
            NewLineHandling = NewLineHandling.Replace,
        };

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
            document.Save(writer);
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
