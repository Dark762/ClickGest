using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace ClickGest.Application.Features.Operations;

internal sealed record ReportCell(object? Value,int Style);
internal sealed record ReportSheet(string Name,List<object[]> Rows,bool Table=true);
internal sealed record ReportChart(string Title,string Source,int Category,int[] Values,int Count,int StartRow,bool Horizontal=false);

/// <summary>Builds native Office Open XML without macros, external links or untrusted formulas.</summary>
internal static class ReportWorkbook
{
    private static readonly XNamespace X="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace P="http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace T="http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace C="http://schemas.openxmlformats.org/drawingml/2006/chart";
    private static readonly XNamespace A="http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace D="http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    internal static ReportCell Money(decimal v)=>new(v,2);
    internal static ReportCell Percent(decimal v)=>new(v,6);
    internal static ReportCell Title(string v)=>new(v,7);
    internal static ReportCell Date(DateTime v)=>new(v.Date,4);
    internal static ReportCell DateTimeCell(DateTime v)=>new(v,5);
    private static string Clean(string? v)=>new((v??"").Where(ch=>!char.IsControl(ch)).Take(32767).ToArray());
    private static string Col(int i){var s="";for(i++;i>0;i=(i-1)/26)s=(char)('A'+(i-1)%26)+s;return s;}
    private static object? Raw(object? value)=>value is ReportCell c?c.Value:value;
    private static string Display(object? value)=>Raw(value) is DateTime d?d.ToString("dd/MM/yyyy HH:mm",Inv):Convert.ToString(Raw(value),Inv)??"";
    private static XElement Cell(object? value,int row,int column,bool header)
    {
        var raw=Raw(value);var style=header?1:value is ReportCell cell?cell.Style:raw is decimal?3:0;
        var result=new XElement(X+"c",new XAttribute("r",Col(column)+row),new XAttribute("s",style));
        if(raw is DateTime date)result.Add(new XElement(X+"v",date.ToOADate().ToString("R",Inv)));
        else if(raw is decimal or int or long or double)result.Add(new XElement(X+"v",Convert.ToString(raw,Inv)));
        else {result.Add(new XAttribute("t","inlineStr"),new XElement(X+"is",new XElement(X+"t",new XAttribute(XNamespace.Xml+"space","preserve"),Clean(Display(raw)))));}
        return result;
    }
    private static XElement Styles()
    {
        XElement Font(int size,string color,bool bold=false)=>new(X+"font",bold?new XElement(X+"b"):null,new XElement(X+"sz",new XAttribute("val",size)),new XElement(X+"color",new XAttribute("rgb",color)),new XElement(X+"name",new XAttribute("val","Calibri")));
        XElement Fill(string pattern,string? color=null)=>new(X+"fill",new XElement(X+"patternFill",new XAttribute("patternType",pattern),color is null?null:new XElement(X+"fgColor",new XAttribute("rgb",color)),color is null?null:new XElement(X+"bgColor",new XAttribute("indexed",64))));
        XElement Xf(int fmt,int font=0,int fill=0)=>new(X+"xf",new XAttribute("numFmtId",fmt),new XAttribute("fontId",font),new XAttribute("fillId",fill),new XAttribute("borderId",0),new XAttribute("xfId",0),new XAttribute("applyNumberFormat",1),new XAttribute("applyFont",1),new XAttribute("applyFill",1));
        string[] formats=["#,##0.00 \"€\";[Red]-#,##0.00 \"€\"","0.######","dd/mm/yyyy","dd/mm/yyyy hh:mm","0.00\"%\""];
        return new(X+"styleSheet",new XElement(X+"numFmts",new XAttribute("count",formats.Length),formats.Select((f,i)=>new XElement(X+"numFmt",new XAttribute("numFmtId",164+i),new XAttribute("formatCode",f)))),
            new XElement(X+"fonts",new XAttribute("count",3),Font(11,"FF17213A"),Font(11,"FFFFFFFF",true),Font(17,"FF5142CA",true)),
            new XElement(X+"fills",new XAttribute("count",3),Fill("none"),Fill("gray125"),Fill("solid","FF28205C")),
            new XElement(X+"borders",new XAttribute("count",1),new XElement(X+"border",new XElement(X+"left"),new XElement(X+"right"),new XElement(X+"top"),new XElement(X+"bottom"),new XElement(X+"diagonal"))),
            new XElement(X+"cellStyleXfs",new XAttribute("count",1),new XElement(X+"xf",new XAttribute("numFmtId",0),new XAttribute("fontId",0),new XAttribute("fillId",0),new XAttribute("borderId",0))),
            new XElement(X+"cellXfs",new XAttribute("count",8),Xf(0),Xf(0,1,2),Xf(164),Xf(165),Xf(166),Xf(167),Xf(168),Xf(0,2)),
            new XElement(X+"cellStyles",new XAttribute("count",1),new XElement(X+"cellStyle",new XAttribute("name","Normal"),new XAttribute("xfId",0),new XAttribute("builtinId",0))));
    }

    internal static byte[] Write(IReadOnlyList<ReportSheet> sheets,IReadOnlyList<ReportChart>? charts=null)
    {
        charts??=[];using var buffer=new MemoryStream();
        using(var z=new ZipArchive(buffer,ZipArchiveMode.Create,true))
        {
            void Entry(string path,XElement xml){using var stream=z.CreateEntry(path,CompressionLevel.Fastest).Open();new XDocument(xml).Save(stream);}
            XElement Override(string path,string kind)=>new(T+"Override",new XAttribute("PartName",path),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument."+kind+"+xml"));
            XElement Link(string id,string type,string target)=>new(P+"Relationship",new XAttribute("Id",id),new XAttribute("Type",R.NamespaceName+"/"+type),new XAttribute("Target",target));
            bool HasTable(ReportSheet s)=>s.Table&&s.Rows.Count>1&&s.Rows[0].Length>0;
            var content=new XElement(T+"Types",new XElement(T+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(T+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")),
                Override("/xl/workbook.xml","spreadsheetml.sheet.main"),Override("/xl/styles.xml","spreadsheetml.styles"));
            var bookLinks=new XElement(P+"Relationships",Link("styles","styles","styles.xml"));
            var bookSheets=new XElement(X+"sheets");
            Entry("_rels/.rels",new XElement(P+"Relationships",Link("rId1","officeDocument","xl/workbook.xml")));
            Entry("xl/styles.xml",Styles());
            for(int i=0;i<sheets.Count;i++)
            {
                var s=sheets[i];var n=i+1;var cols=s.Rows.Max(r=>r.Length);var range=$"A1:{Col(cols-1)}{s.Rows.Count}";
                var drawing=i==0&&charts.Count>0;
                content.Add(Override($"/xl/worksheets/sheet{n}.xml","spreadsheetml.worksheet"));
                bookLinks.Add(Link("rId"+n,"worksheet",$"worksheets/sheet{n}.xml"));
                bookSheets.Add(new XElement(X+"sheet",new XAttribute("name",s.Name),new XAttribute("sheetId",n),new XAttribute(R+"id","rId"+n)));
                var sheet=new XElement(X+"worksheet",new XAttribute(XNamespace.Xmlns+"r",R),
                    new XElement(X+"dimension",new XAttribute("ref",range)),
                    new XElement(X+"sheetViews",new XElement(X+"sheetView",new XAttribute("workbookViewId",0),s.Table?new XElement(X+"pane",new XAttribute("ySplit",1),new XAttribute("topLeftCell","A2"),new XAttribute("activePane","bottomLeft"),new XAttribute("state","frozen")):null)),
                    new XElement(X+"cols",Enumerable.Range(0,cols).Select(j=>new XElement(X+"col",new XAttribute("min",j+1),new XAttribute("max",j+1),new XAttribute("width",Math.Clamp(s.Rows.Take(250).Max(r=>j<r.Length?Display(r[j]).Length:0)+4,13,48)),new XAttribute("customWidth",1)))),
                    new XElement(X+"sheetData",s.Rows.Select((r,k)=>new XElement(X+"row",new XAttribute("r",k+1),k==0?new XAttribute("ht",26):null,k==0?new XAttribute("customHeight",1):null,r.Select((v,j)=>Cell(v,k+1,j,s.Table&&k==0))))));
                var links=new XElement(P+"Relationships");
                if(drawing){sheet.Add(new XElement(X+"drawing",new XAttribute(R+"id","drawing")));links.Add(Link("drawing","drawing","../drawings/drawing1.xml"));}
                if(HasTable(s))
                {
                    content.Add(Override($"/xl/tables/table{n}.xml","spreadsheetml.table"));
                    links.Add(Link("table","table",$"../tables/table{n}.xml"));
                    sheet.Add(new XElement(X+"tableParts",new XAttribute("count",1),new XElement(X+"tablePart",new XAttribute(R+"id","table"))));
                    Entry($"xl/tables/table{n}.xml",new XElement(X+"table",new XAttribute("id",n),new XAttribute("name","Tabla"+n),new XAttribute("displayName","Tabla"+n),new XAttribute("ref",range),new XAttribute("totalsRowShown",0),
                        new XElement(X+"autoFilter",new XAttribute("ref",range)),
                        new XElement(X+"tableColumns",new XAttribute("count",cols),s.Rows[0].Select((v,j)=>new XElement(X+"tableColumn",new XAttribute("id",j+1),new XAttribute("name",Clean(Display(v)))))),
                        new XElement(X+"tableStyleInfo",new XAttribute("name","TableStyleMedium2"),new XAttribute("showFirstColumn",0),new XAttribute("showLastColumn",0),new XAttribute("showRowStripes",1),new XAttribute("showColumnStripes",0))));
                }
                Entry($"xl/worksheets/sheet{n}.xml",sheet);
                if(links.HasElements)Entry($"xl/worksheets/_rels/sheet{n}.xml.rels",links);
            }
            if(charts.Count>0)
            {
                content.Add(Override("/xl/drawings/drawing1.xml","drawing"));
                var drawing=new XElement(D+"wsDr",new XAttribute(XNamespace.Xmlns+"a",A),new XAttribute(XNamespace.Xmlns+"r",R));
                var links=new XElement(P+"Relationships");
                XElement Marker(string name,int col,int row)=>new(D+name,new XElement(D+"col",col),new XElement(D+"colOff",0),new XElement(D+"row",row),new XElement(D+"rowOff",0));
                for(int i=0;i<charts.Count;i++)
                {
                    var chart=charts[i];var n=i+1;
                    content.Add(Override($"/xl/charts/chart{n}.xml","drawingml.chart"));
                    links.Add(Link("rId"+n,"chart",$"../charts/chart{n}.xml"));
                    drawing.Add(new XElement(D+"twoCellAnchor",Marker("from",0,chart.StartRow),Marker("to",8,chart.StartRow+16),
                        new XElement(D+"graphicFrame",new XAttribute("macro",""),new XElement(D+"nvGraphicFramePr",new XElement(D+"cNvPr",new XAttribute("id",n),new XAttribute("name","Gráfico "+n)),new XElement(D+"cNvGraphicFramePr")),
                            new XElement(D+"xfrm",new XElement(A+"off",new XAttribute("x",0),new XAttribute("y",0)),new XElement(A+"ext",new XAttribute("cx",0),new XAttribute("cy",0))),
                            new XElement(A+"graphic",new XElement(A+"graphicData",new XAttribute("uri",C.NamespaceName),new XElement(C+"chart",new XAttribute(R+"id","rId"+n))))),new XElement(D+"clientData")));
                    Entry($"xl/charts/chart{n}.xml",Chart(chart,sheets.Single(s=>s.Name==chart.Source)));
                }
                Entry("xl/drawings/drawing1.xml",drawing);Entry("xl/drawings/_rels/drawing1.xml.rels",links);
            }
            Entry("[Content_Types].xml",content);
            Entry("xl/workbook.xml",new XElement(X+"workbook",new XAttribute(XNamespace.Xmlns+"r",R),new XElement(X+"bookViews",new XElement(X+"workbookView")),bookSheets));
            Entry("xl/_rels/workbook.xml.rels",bookLinks);
        }
        return buffer.ToArray();
    }
    private static XElement Chart(ReportChart chart,ReportSheet source)
    {
        XElement V(string n,object v)=>new(C+n,new XAttribute("val",v));
        string Formula(int col,int start,int end)=>$"'{source.Name}'!${Col(col)}${start}:${Col(col)}${end}";
        XElement Cache(int col,bool number)
        {
            var data=source.Rows.Skip(1).Take(chart.Count).ToArray();
            return new(C+(number?"numCache":"strCache"),number?new XElement(C+"formatCode","General"):null,V("ptCount",data.Length),
                data.Select((r,i)=>new XElement(C+"pt",new XAttribute("idx",i),new XElement(C+"v",Display(r[col])))));
        }
        var plot=new XElement(C+"plotArea",new XElement(C+"layout"));
        var bars=new XElement(C+"barChart",V("barDir",chart.Horizontal?"bar":"col"),V("grouping","clustered"),V("varyColors",0));
        for(int i=0;i<chart.Values.Length;i++)
        {
            var col=chart.Values[i];
            bars.Add(new XElement(C+"ser",V("idx",i),V("order",i),new XElement(C+"tx",new XElement(C+"v",Display(source.Rows[0][col]))),
                new XElement(C+"spPr",new XElement(A+"solidFill",new XElement(A+"srgbClr",new XAttribute("val",i%2==0?"5142CA":"168052")))),
                new XElement(C+"cat",new XElement(C+"strRef",new XElement(C+"f",Formula(chart.Category,2,chart.Count+1)),Cache(chart.Category,false))),
                new XElement(C+"val",new XElement(C+"numRef",new XElement(C+"f",Formula(col,2,chart.Count+1)),Cache(col,true)))));
        }
        bars.Add(V("gapWidth",70),V("overlap",0),V("axId",100),V("axId",200));plot.Add(bars);
        XElement Axis(bool category,int id,int cross,string pos)=>new(C+(category?"catAx":"valAx"),V("axId",id),new XElement(C+"scaling",V("orientation","minMax")),V("delete",0),V("axPos",pos),
            category?null:new XElement(C+"majorGridlines"),V("tickLblPos","nextTo"),V("crossAx",cross),V("crosses","autoZero"),category?V("auto",1):V("crossBetween","between"));
        plot.Add(Axis(true,100,200,chart.Horizontal?"l":"b"),Axis(false,200,100,chart.Horizontal?"b":"l"));
        return new(C+"chartSpace",new XAttribute(XNamespace.Xmlns+"a",A),new XElement(C+"chart",
            new XElement(C+"title",new XElement(C+"tx",new XElement(C+"rich",new XElement(A+"bodyPr"),new XElement(A+"lstStyle"),new XElement(A+"p",new XElement(A+"r",new XElement(A+"t",chart.Title))))),new XElement(C+"layout")),
            plot,chart.Values.Length>1?new XElement(C+"legend",V("legendPos","b"),new XElement(C+"layout")):null,V("plotVisOnly",1)));
    }
}
