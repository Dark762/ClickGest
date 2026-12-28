using Microsoft.VisualBasic.FileIO;

namespace ClickGest.Application.Common;

public static class ImportCsvDialect
{
    // Excel reads the optional sep directive on opening a CSV. Other tools may
    // remove it when saving. Select exactly one dialect from the expected header.
    public static string ExcelTemplate(string header)=>"sep=;\r\n"+header+"\r\n";

    public static TextFieldParser? Open(string csv,string header,out int lineOffset)
    {
        lineOffset=0;
        var text=csv.TrimStart('\uFEFF');
        string[] delimiters=[";",",","\t"];
        using(var reader=new StringReader(text))
        {
            var first=reader.ReadLine();
            if(first?.StartsWith("sep=",StringComparison.OrdinalIgnoreCase)==true)
            {
                if(first.Length!=5||!delimiters.Contains(first[4..]))return null;
                delimiters=[first[4..]];
                text=reader.ReadToEnd();
                lineOffset=1;
            }
        }
        var expected=header.Split(';');
        foreach(var delimiter in delimiters)
        {
            var parser=new TextFieldParser(new StringReader(text));
            parser.SetDelimiters(delimiter);
            parser.HasFieldsEnclosedInQuotes=true;
            parser.TrimWhiteSpace=false;
            try
            {
                var fields=parser.ReadFields();
                if(fields is not null&&fields.SequenceEqual(expected,StringComparer.OrdinalIgnoreCase))return parser;
            }
            catch(MalformedLineException){}
            parser.Dispose();
        }
        return null;
    }
    public static bool TryState(string value,out bool active)
    {
        switch(value.Trim().ToLowerInvariant())
        {
            case "true": case "verdadero": case "sí": case "si": case "1":
                active=true;return true;
            case "false": case "falso": case "no": case "0":
                active=false;return true;
            default: active=false;return false;
        }
    }
}
