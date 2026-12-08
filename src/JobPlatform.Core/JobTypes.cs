using System.Text.Json;
namespace JobPlatform.Core;
public static class JobTypes
{
    public const string Report = "report.generate";
    public const string FileProcess = "file.process";
    public static string Validate(string type, JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object) return "Payload must be a JSON object.";
        if (type == Report)
        {
            var p = payload.Deserialize<ReportPayload>();
            if (p is null || string.IsNullOrWhiteSpace(p.Name) || p.Columns is null || p.Rows is null) return "Report requires name, columns, and rows.";
            if (p.Rows.Any(r => r.Length != p.Columns.Length)) return "Every report row must match the number of columns.";
            if (p.Rows.Length > 5000) return "Report supports at most 5000 rows.";
            return "";
        }
        if (type == FileProcess)
        {
            var p = payload.Deserialize<FileProcessPayload>();
            if (p is null || string.IsNullOrWhiteSpace(p.FileName) || string.IsNullOrWhiteSpace(p.ContentBase64)) return "File process requires fileName and contentBase64.";
            if (p.ContentBase64.Length > 5_000_000) return "Encoded file payload is too large (max 5 MB).";
            try { Convert.FromBase64String(p.ContentBase64); } catch { return "contentBase64 must be valid Base64."; }
            return "";
        }
        return "Unsupported job type. Supported types: report.generate, file.process.";
    }
}
