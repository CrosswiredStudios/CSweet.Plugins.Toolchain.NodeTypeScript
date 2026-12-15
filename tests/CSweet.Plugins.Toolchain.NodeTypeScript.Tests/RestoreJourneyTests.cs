using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using CSweet.Agent.SDK;
using CSweet.Agent.Testing;
using CSweet.WorkManagement.Contracts;

namespace CSweet.Plugins.Toolchain.NodeTypeScript.Tests;

public class RestoreJourneyTests
{
    [Theory, Trait("Category", "AgentHarness")]
    [InlineData("approved", null)]
    [InlineData("review", "npm-approval-required")]
    [InlineData("changed", "node-toolchain-failed")]
    public async Task MissingCacheResumesOnlyVerifiedBuildOnce(string mode, string? error)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var root = dir.FullName;
            var output = Directory.CreateDirectory(Path.Combine(root,"output")).FullName;
            var id = Guid.NewGuid();
            var content = "fixture-only"u8.ToArray();
            var pin = new { resolved = "https://registry.npmjs.org/vite/-/vite-8.4.4.tgz",
                integrity = "sha512-" + Convert.ToBase64String(SHA512.HashData(content)) };
            File.WriteAllText(Path.Combine(root,"package-lock.json"), JsonSerializer.Serialize(new
                { packages = new Dictionary<string,object> { ["node_modules/vite"] = pin } }));
            File.WriteAllText(Path.Combine(root,"package.json"), """{"devDependencies":{"vite":"8.4.4"},"scripts":{"build":"vite build"}}""");
            var build = JsonSerializer.Deserialize<DeliveryBuildV2>("{}")! with { Id = id, Revision = 1, Status = "Queued",
                RecipeKey = "vite.static.v1", DefinitionDigest = new string('a',64), SourceRevision = new string('b',40),
                Configuration = JsonSerializer.SerializeToElement(new {}), Outputs = [] };
            var reports = new List<ReportBuildV2Request>();
            var platform = new AgentTestRuntime()
                .RegisterCapability<ReadBuildV2Request,IReadOnlyList<DeliveryBuildV2>>(PlatformCapabilities.BuildRead,
                    (_,_) => Task.FromResult<IReadOnlyList<DeliveryBuildV2>>([build]))
                .RegisterCapability<ClaimBuildRequest, DeliveryBuildV2>(PlatformCapabilities.BuildClaim,
                    (_,_) => Task.FromResult(build = build with { Status = "Claimed", ClaimId = Guid.NewGuid(), Attempt = 1 }))
                .RegisterCapability<HeartbeatBuildRequest, DeliveryBuildV2>(PlatformCapabilities.BuildHeartbeat,
                    (_,_) => Task.FromResult(build))
                .RegisterCapability<ReportBuildV2Request, DeliveryBuildV2>(PlatformCapabilities.BuildReport,
                    (r,_) => { reports.Add(r); return Task.FromResult(build = build with { Status = r.Status }); });
            var ci = 0;
            ToolchainServiceAgent Agent() => new()
            {
                OpenBroker = () => new HttpClient(new Broker(mode,content,id)) { BaseAddress = new("http://localhost") },
                Sandbox = key => key.EndsWith("INPUT_ROOT") ? root : output,
                Execute = (tool,args,_,_) =>
                {
                    if (args[0] == "--version") return Task.FromResult(tool == "node" ? "24.15.0" : "11.12.1");
                    if (args[0] == "ci" && ++ci == 1) throw new InvalidOperationException("npm error code ENOTCACHED");
                    if (args[0] == "cache")
                    {
                        Assert.Contains("--offline", args);
                        Assert.Contains("--ignore-scripts", args);
                        Assert.Equal(content, File.ReadAllBytes(args[^1]));
                    }
                    if (args[0] == "run")
                    {
                        Directory.CreateDirectory(Path.Combine(root,"node_modules/vite"));
                        File.WriteAllText(Path.Combine(root,"node_modules/vite/package.json"),"""{"version":"8.4.4"}""");
                        Directory.CreateDirectory(Path.Combine(root,"dist"));
                        File.WriteAllText(Path.Combine(root,"dist/index.html"),"site");
                        File.WriteAllText(Path.Combine(output,".csweet-output-uploaded"),"ok");
                    }
                    return Task.FromResult("ok");
                }
            };
            var delivery = Guid.NewGuid();
            for (var i=0;i<2;i++)
                await new AgentTestHost(Agent(),platform).DeliverEventAsync(WorkstreamEventNames.BuildRequestedV1,
                    new { aggregateId = id, data = new {} },delivery);
            var report = Assert.Single(reports);
            Assert.Equal(id,report.BuildId);
            Assert.Equal(error,report.FailureCode);
            Assert.Equal(error == null ? "Succeeded" : "Failed",report.Status);
            Assert.Equal(error == null ? 2 : 1,ci);
        }
        finally { dir.Delete(true); }
    }

    private sealed class Broker(string mode, byte[] bytes, Guid id) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Assert.Equal("/build/fetch",request.RequestUri!.AbsolutePath);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            Assert.StartsWith($"csweet-npm://build/{id:N}/",json.RootElement.GetProperty("url").GetString());
            if (mode == "review") return new(HttpStatusCode.Forbidden);
            var reply = new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new ByteArrayContent(mode == "changed" ? [0] : bytes) };
            reply.Headers.Add("X-CSweet-Complete","true");
            return reply;
        }
    }
}
