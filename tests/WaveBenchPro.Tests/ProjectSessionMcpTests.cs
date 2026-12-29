using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using WaveBench.Mcp;
using Xunit;

namespace WaveBenchPro.Tests;

public sealed class ProjectSessionMcpTests
{
    private sealed class FakeProjectSession : IProjectSession
    {
        private readonly ProjectWorkspace workspace = new();
        public int PlayCount { get; private set; }
        public int StopCount { get; private set; }
        public int RefreshCount { get; private set; }
        public List<AudioDocument> AddedDocuments { get; } = new();

        public MultitrackProject CurrentProject => workspace.Project;
        public ProjectWorkspace SharedWorkspace => workspace;
        public Task<T> InvokeOnSessionAsync<T>(Func<Task<T>> action) => action();
        public Task<T> InvokeOnSessionAsync<T>(Func<T> action) => Task.FromResult(action());
        public Task<bool> PrepareSharedEditAsync() => Task.FromResult(true);
        public void RefreshSharedEdit(IEnumerable<AudioDocument> adoptedDocuments) => RefreshCount++;
        public void RefreshUi() => RefreshCount++;
        public void AddDocument(AudioDocument document) => AddedDocuments.Add(document);
        public void Play() => PlayCount++;
        public void Stop() => StopCount++;
    }

    [Fact]
    public async Task McpServer_OperatesThroughIProjectSessionWithoutMainWindow()
    {
        var session = new FakeProjectSession();
        using var server = new McpServer(session);

        var playReq = new JsonRpcRequest
        {
            Id = 1,
            Method = "tools/call",
            Params = JsonDocument.Parse("""{"name":"play_project","arguments":{"action":"play"}}""").RootElement
        };
        var playResp = await server.HandleRequest(playReq);
        playResp.Error.Should().BeNull();
        session.PlayCount.Should().Be(1);

        var stopReq = new JsonRpcRequest
        {
            Id = 2,
            Method = "tools/call",
            Params = JsonDocument.Parse("""{"name":"play_project","arguments":{"action":"stop"}}""").RootElement
        };
        var stopResp = await server.HandleRequest(stopReq);
        stopResp.Error.Should().BeNull();
        session.StopCount.Should().Be(1);

        var summaryReq = new JsonRpcRequest
        {
            Id = 3,
            Method = "tools/call",
            Params = JsonDocument.Parse("""{"name":"get_project_summary","arguments":{}}""").RootElement
        };
        var summaryResp = await server.HandleRequest(summaryReq);
        summaryResp.Error.Should().BeNull();
    }
}
