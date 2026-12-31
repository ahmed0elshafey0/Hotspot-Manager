using System.IO;
using System.IO.Compression;
using System.Xml;

namespace HotspotManager.Services;

// Minimal single-sheet XLSX. Inline strings keep host names and aliases literal.
internal static class ReportWorkbook
{
    private const string Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Document = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Package = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static void Write(string filename, IReadOnlyList<string[]> rows, bool rtl)
    {
        using var file = new FileStream(filename,FileMode.CreateNew,FileAccess.Write);
        Write(file,rows,rtl);
    }

    internal static void Write(Stream output, IReadOnlyList<string[]> rows, bool rtl)
    {
        using var zip = new ZipArchive(output,ZipArchiveMode.Create,leaveOpen:true);
        void Part(string path,string content)
        {
            using var writer = new StreamWriter(zip.CreateEntry(path).Open());
            writer.Write(content);
        }
        Part("[Content_Types].xml","""
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
            <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
            <Default Extension="xml" ContentType="application/xml"/>
            <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
            <Override PartName="/xl/worksheets/report.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
            </Types>
            """);
        Part("_rels/.rels",$"""
            <Relationships xmlns="{Package}"><Relationship Id="rId1" Type="{Document}/officeDocument" Target="xl/workbook.xml"/></Relationships>
            """);
        Part("xl/workbook.xml",$"""
            <workbook xmlns="{Sheet}" xmlns:r="{Document}"><sheets><sheet name="RoutePilot" sheetId="1" r:id="rId1"/></sheets></workbook>
            """);
        Part("xl/_rels/workbook.xml.rels",$"""
            <Relationships xmlns="{Package}"><Relationship Id="rId1" Type="{Document}/worksheet" Target="worksheets/report.xml"/></Relationships>
            """);
        using var stream = zip.CreateEntry("xl/worksheets/report.xml").Open();
        using var xml = XmlWriter.Create(stream,new XmlWriterSettings { NewLineHandling=NewLineHandling.Entitize });
        xml.WriteStartElement("worksheet",Sheet);
        xml.WriteRaw($"<sheetViews><sheetView workbookViewId=\"0\" rightToLeft=\"{(rtl?1:0)}\"><pane ySplit=\"1\" topLeftCell=\"A2\" state=\"frozen\"/></sheetView></sheetViews>");
        xml.WriteRaw($"<cols><col min=\"1\" max=\"{rows[0].Length}\" width=\"26\" customWidth=\"1\"/></cols>");
        xml.WriteStartElement("sheetData",Sheet);
        foreach (var row in rows)
        {
            xml.WriteStartElement("row",Sheet);
            foreach (var value in row)
            {
                xml.WriteStartElement("c",Sheet);
                xml.WriteAttributeString("t","inlineStr");
                xml.WriteStartElement("is",Sheet);
                xml.WriteStartElement("t",Sheet);
                xml.WriteAttributeString("xml","space",null,"preserve");
                xml.WriteString(value);
                xml.WriteEndElement();
                xml.WriteEndElement();
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteEndElement();
    }
}
