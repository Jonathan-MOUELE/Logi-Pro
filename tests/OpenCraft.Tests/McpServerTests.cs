using System.Text.Json;
using OpenCraft.Automation.Mcp;
using OpenCraft.Engine;
using OpenCraft.Rendering;
using Xunit;

namespace OpenCraft.Tests;

public class McpServerTests
{
    [Fact]
    public void McpStdioServerHandlesInitializeToolsListCallAndResources()
    {
        var session = new StudioSession(new RenderingExportService());
        var server = new McpStdioServer(session);

        // 1. initialize
        string? initResp = server.ProcessLine("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""");
        Assert.NotNull(initResp);
        using (var doc = JsonDocument.Parse(initResp!))
        {
            Assert.Equal("2024-11-05", doc.RootElement.GetProperty("result").GetProperty("protocolVersion").GetString());
        }

        // 2. notification returns null
        string? notifResp = server.ProcessLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        Assert.Null(notifResp);

        // 3. tools/list
        string? listResp = server.ProcessLine("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        Assert.NotNull(listResp);
        using (var doc = JsonDocument.Parse(listResp!))
        {
            var tools = doc.RootElement.GetProperty("result").GetProperty("tools");
            Assert.True(tools.GetArrayLength() >= 35);
        }

        // 4. tools/call -> color_set_primary + export_frame_png
        string? callResp = server.ProcessLine("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"color_set_primary","arguments":{"exposure":0.75,"saturation":1.3}}}""");
        Assert.NotNull(callResp);
        using (var doc = JsonDocument.Parse(callResp!))
        {
            Assert.False(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
        }
        Assert.Equal(0.75f, session.Project.Timeline.FindClip("clip_01", out _)!.ColorGrade.Exposure, 3);

        // 5. resources/read
        string? resResp = server.ProcessLine("""{"jsonrpc":"2.0","id":4,"method":"resources/read","params":{"uri":"opencraft://project/state"}}""");
        Assert.NotNull(resResp);
        using (var doc = JsonDocument.Parse(resResp!))
        {
            string? text = doc.RootElement.GetProperty("result").GetProperty("contents")[0].GetProperty("text").GetString();
            Assert.Contains("clip_01", text);
        }
    }
}
