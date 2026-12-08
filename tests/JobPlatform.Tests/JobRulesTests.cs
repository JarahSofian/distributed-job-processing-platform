using System.Text.Json;
using JobPlatform.Core;
using Xunit;
namespace JobPlatform.Tests;
public class JobRulesTests
{
 [Fact] public void ReportPayload_IsAccepted_WhenRowsMatchColumns() { using var doc=JsonDocument.Parse("{\"name\":\"demo\",\"columns\":[\"id\"],\"rows\":[[\"1\"]]}"); Assert.Equal("",JobTypes.Validate(JobTypes.Report,doc.RootElement)); }
 [Fact] public void ReportPayload_IsRejected_WhenRowShapeDiffers() { using var doc=JsonDocument.Parse("{\"name\":\"demo\",\"columns\":[\"id\",\"name\"],\"rows\":[[\"1\"]]}"); Assert.Contains("row",JobTypes.Validate(JobTypes.Report,doc.RootElement)); }
 [Fact] public void UnknownType_IsRejected() { using var doc=JsonDocument.Parse("{}"); Assert.Contains("Unsupported",JobTypes.Validate("arbitrary",doc.RootElement)); }
 [Fact] public void FilePayload_RequiresValidBase64() { using var doc=JsonDocument.Parse("{\"fileName\":\"x.txt\",\"contentBase64\":\"%%%\"}"); Assert.Contains("Base64",JobTypes.Validate(JobTypes.FileProcess,doc.RootElement)); }
}
