using System.Globalization;
using System.IO.Compression;
using System.Xml;

namespace NextORM.Core.Tests;

internal static class FileWorkbookFixture
{
    private const string SheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    internal static void Write(string path, bool xlsx, bool reorder, int count = 3, bool wide = false, bool missingCache = false)
    {
        if (!xlsx)
        {
            using var csv = File.CreateText(path);
            csv.WriteLine(reorder ? "Label,Amount" : "Amount,Label");
            for (int i = 0; i < count; i++)
            {
                var amount = Amount(i, count, wide);
                var label = Label(i, wide);
                csv.WriteLine(reorder ? FormattableString.Invariant($"{label},{amount}") : FormattableString.Invariant($"{amount},{label}"));
            }
            return;
        }
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        Text(zip, "[Content_Types].xml", """
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/sharedStrings.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"/>
              <Override PartName="/xl/tables/table1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml"/>
              <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
            </Types>
            """);
        Text(zip, "_rels/.rels", $"""<Relationships xmlns="{PackageNamespace}"><Relationship Id="workbook" Type="{RelationshipNamespace}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
        Text(zip, "xl/workbook.xml", $"""
            <workbook xmlns="{SheetNamespace}" xmlns:r="{RelationshipNamespace}">
              <sheets><sheet name="Data" sheetId="1" r:id="s1"/><sheet name="Summary" sheetId="2" r:id="s2"/></sheets>
              <definedNames><definedName name="NamedRange">Data!$A$1:$B$4</definedName></definedNames>
            </workbook>
            """);
        Text(zip, "xl/_rels/workbook.xml.rels", $"""
            <Relationships xmlns="{PackageNamespace}">
              <Relationship Id="s1" Type="{RelationshipNamespace}/worksheet" Target="worksheets/sheet1.xml"/>
              <Relationship Id="s2" Type="{RelationshipNamespace}/worksheet" Target="worksheets/sheet2.xml"/>
              <Relationship Id="strings" Type="{RelationshipNamespace}/sharedStrings" Target="sharedStrings.xml"/>
              <Relationship Id="styles" Type="{RelationshipNamespace}/styles" Target="styles.xml"/>
            </Relationships>
            """);
        Text(zip, "xl/worksheets/sheet2.xml", $"""
            <worksheet xmlns="{SheetNamespace}">
              <sheetData>
                <row r="1"><c r="A1" t="s"><v>0</v></c></row>
                <row r="2"><c r="A2"><v>42</v></c></row>
              </sheetData>
            </worksheet>
            """);
        Text(zip, "xl/worksheets/_rels/sheet1.xml.rels", $"""<Relationships xmlns="{PackageNamespace}"><Relationship Id="table1" Type="{RelationshipNamespace}/table" Target="../tables/table1.xml"/></Relationships>""");
        Text(zip, "xl/tables/table1.xml", $"""<table xmlns="{SheetNamespace}" id="1" name="ExcelTable" displayName="ExcelTable" ref="A1:B4"><tableColumns count="2"><tableColumn id="1" name="Amount"/><tableColumn id="2" name="Label"/></tableColumns></table>""");
        var styleCount = wide ? Math.Min(count, 60000) : 1;
        using (var xml = Xml(zip, "xl/styles.xml"))
        {
            xml.WriteStartElement("styleSheet", SheetNamespace);
            xml.WriteStartElement("cellXfs", SheetNamespace);
            xml.WriteAttributeString("count", Number(styleCount));
            for (int i = 0; i < styleCount; i++)
            {
                xml.WriteStartElement("xf", SheetNamespace);
                xml.WriteAttributeString("numFmtId", "0");
                xml.WriteAttributeString("xfId", "0");
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        using (var xml = Xml(zip, "xl/sharedStrings.xml"))
        {
            xml.WriteStartElement("sst", SheetNamespace);
            Shared("Amount");
            Shared("Label");
            for (int i = 0; i < count; i++)
                Shared(Label(i, wide));
            void Shared(string label)
            {
                xml.WriteStartElement("si", SheetNamespace);
                xml.WriteElementString("t", SheetNamespace, label);
                xml.WriteEndElement();
            }
        }
        using (var xml = Xml(zip, "xl/worksheets/sheet1.xml"))
        {
            xml.WriteStartElement("worksheet", SheetNamespace);
            xml.WriteStartElement("sheetData", SheetNamespace);
            xml.WriteStartElement("row", SheetNamespace);
            Cell("A1", "s", reorder ? "1" : "0");
            Cell("B1", "s", reorder ? "0" : "1");
            xml.WriteEndElement();
            for (int i = 0; i < count; i++)
            {
                var row = Number(i + 2);
                xml.WriteStartElement("row", SheetNamespace);
                xml.WriteAttributeString("r", row);
                if (reorder)
                    Cell("A" + row, "s", Number(i + 2));
                Cell((reorder ? "B" : "A") + row, null, missingCache && i == 0 ? null : Number(Amount(i, count, wide)),
                    formula: !wide && i == 0, style: wide ? Number(i % styleCount) : null);
                if (!reorder)
                    Cell("B" + row, "s", Number(i + 2));
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
            xml.WriteStartElement("tableParts", SheetNamespace);
            xml.WriteAttributeString("count", "1");
            xml.WriteStartElement("tablePart", SheetNamespace);
            xml.WriteAttributeString("r", "id", RelationshipNamespace, "table1");
            xml.WriteEndElement();
            xml.WriteEndElement();
            void Cell(string address, string? type, string? value, bool formula = false, string? style = null)
            {
                xml.WriteStartElement("c", SheetNamespace);
                xml.WriteAttributeString("r", address);
                if (type is not null)
                    xml.WriteAttributeString("t", type);
                if (style is not null)
                    xml.WriteAttributeString("s", style);
                if (formula)
                    xml.WriteElementString("f", SheetNamespace, "100+200");
                if (value is not null)
                    xml.WriteElementString("v", SheetNamespace, value);
                xml.WriteEndElement();
            }
        }
    }

    /// <summary>
    /// XLSX variant of the 3-row Data sheet (10/item0, missing Amount/item1,
    /// 30/item2): the middle row omits its Amount cell entirely, so a nullable
    /// Amount property binds to null for that row. Additive helper for #627;
    /// <see cref="Write"/> is unchanged.
    /// </summary>
    internal static void WriteWithMissingAmountCell(string path)
    {
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        Text(zip, "[Content_Types].xml", """
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/sharedStrings.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"/>
              <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
              <Override PartName="/xl/tables/table1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml"/>
            </Types>
            """);
        Text(zip, "_rels/.rels", $"""<Relationships xmlns="{PackageNamespace}"><Relationship Id="workbook" Type="{RelationshipNamespace}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
        Text(zip, "xl/workbook.xml", $"""
            <workbook xmlns="{SheetNamespace}" xmlns:r="{RelationshipNamespace}">
              <sheets><sheet name="Data" sheetId="1" r:id="s1"/><sheet name="Summary" sheetId="2" r:id="s2"/></sheets>
            </workbook>
            """);
        Text(zip, "xl/_rels/workbook.xml.rels", $"""
            <Relationships xmlns="{PackageNamespace}">
              <Relationship Id="s1" Type="{RelationshipNamespace}/worksheet" Target="worksheets/sheet1.xml"/>
              <Relationship Id="s2" Type="{RelationshipNamespace}/worksheet" Target="worksheets/sheet2.xml"/>
              <Relationship Id="strings" Type="{RelationshipNamespace}/sharedStrings" Target="sharedStrings.xml"/>
              <Relationship Id="styles" Type="{RelationshipNamespace}/styles" Target="styles.xml"/>
            </Relationships>
            """);
        Text(zip, "xl/worksheets/sheet2.xml", $"""
            <worksheet xmlns="{SheetNamespace}">
              <sheetData>
                <row r="1"><c r="A1" t="s"><v>0</v></c></row>
                <row r="2"><c r="A2"><v>42</v></c></row>
              </sheetData>
            </worksheet>
            """);
        Text(zip, "xl/worksheets/_rels/sheet1.xml.rels", $"""<Relationships xmlns="{PackageNamespace}"><Relationship Id="table1" Type="{RelationshipNamespace}/table" Target="../tables/table1.xml"/></Relationships>""");
        Text(zip, "xl/tables/table1.xml", $"""<table xmlns="{SheetNamespace}" id="1" name="ExcelTable" displayName="ExcelTable" ref="A1:B4"><tableColumns count="2"><tableColumn id="1" name="Amount"/><tableColumn id="2" name="Label"/></tableColumns></table>""");
        using (var xml = Xml(zip, "xl/styles.xml"))
        {
            xml.WriteStartElement("styleSheet", SheetNamespace);
            xml.WriteStartElement("cellXfs", SheetNamespace);
            xml.WriteAttributeString("count", "1");
            xml.WriteStartElement("xf", SheetNamespace);
            xml.WriteAttributeString("numFmtId", "0");
            xml.WriteAttributeString("xfId", "0");
            xml.WriteEndElement();
        }
        using (var xml = Xml(zip, "xl/sharedStrings.xml"))
        {
            xml.WriteStartElement("sst", SheetNamespace);
            Shared("Amount");
            Shared("Label");
            Shared("item0");
            Shared("item1");
            Shared("item2");
            void Shared(string label)
            {
                xml.WriteStartElement("si", SheetNamespace);
                xml.WriteElementString("t", SheetNamespace, label);
                xml.WriteEndElement();
            }
        }
        using (var xml = Xml(zip, "xl/worksheets/sheet1.xml"))
        {
            xml.WriteStartElement("worksheet", SheetNamespace);
            xml.WriteStartElement("sheetData", SheetNamespace);
            Row("1", ("A1", "s", "0"), ("B1", "s", "1"));
            Row("2", ("A2", null, "10"), ("B2", "s", "2"));
            Row("3", ("B3", "s", "3"));
            Row("4", ("A4", null, "30"), ("B4", "s", "4"));
            void Row(string number, params (string Address, string? Type, string Value)[] cells)
            {
                xml.WriteStartElement("row", SheetNamespace);
                xml.WriteAttributeString("r", number);
                foreach (var (address, type, value) in cells)
                {
                    xml.WriteStartElement("c", SheetNamespace);
                    xml.WriteAttributeString("r", address);
                    if (type is not null)
                        xml.WriteAttributeString("t", type);
                    xml.WriteElementString("v", SheetNamespace, value);
                    xml.WriteEndElement();
                }
                xml.WriteEndElement();
            }
        }
    }

    private static XmlWriter Xml(ZipArchive zip, string path) => XmlWriter.Create(zip.CreateEntry(path).Open(), new XmlWriterSettings { CloseOutput = true });
    private static void Text(ZipArchive zip, string path, string text)
    {
        using var writer = new StreamWriter(zip.CreateEntry(path).Open());
        writer.Write(text);
    }
    private static int Amount(int i, int count, bool wide) => wide ? count - i : i switch { 0 => 10, 1 => 2, _ => 30 };
    private static string Number(int i) => i.ToString(CultureInfo.InvariantCulture);
    private static string Label(int i, bool wide) => wide ? Number(i).PadLeft(512, 'x') : "item" + Number(i);
}
