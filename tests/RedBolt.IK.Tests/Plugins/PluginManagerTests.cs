// Copyright (c) 2026 RedBolt and contributors.
namespace RedBolt.Tests;

using RedBolt.IO;
using RedBolt.IK;
using RedBolt.IK.Editor;
using RedBolt.Editor.Core;
using RedBolt.Editor.Project;
using RedBolt.Engine;
using RedBolt.Plugins;
using RedBolt.Resource;
using RedBolt.Utility;
using RedBolt.UserCode.Desktop;
using System.Runtime.Loader;
using File = global::System.IO.File;

[Collection(nameof(HeadlessEngineCollection))]
public sealed class PluginManagerTests
{
    public PluginManagerTests(HeadlessEngineFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void IK_companion_auto_loads_runtime_and_retargeting_reflection()
    {
        var assemblyPath = typeof(IKEditorPlugin).Assembly.Location;
        var editorPlugins = RedBolt.Core.Context.Instance.GetSubsystem<EditorPluginManager>()!;
        using (var manager = new PluginManager())
        {
            var catalog = new ManagedPluginCatalog([Path.GetDirectoryName(assemblyPath)!]);
            var descriptor = Assert.Single(catalog.Scan(),
                static candidate => candidate.Name == "RedBolt.IK.Editor");
            Assert.True(descriptor.AutoLoad);
            Assert.Equal(PluginReloadPolicy.ProcessResident, descriptor.ReloadPolicy);

            catalog.Populate(manager);
            manager.Commit();

            Assert.Empty(manager.LoadedPlugins);
            Assert.NotNull(manager.GetPlugin("RedBolt.IK.Editor", true));
            Assert.Contains(editorPlugins.Plugins,
                static plugin => plugin.Name == "IK.DefaultRetargetTransformer");
            using var solver = Assert.IsType<IKSolver>(
                RedBolt.Core.Context.Instance.CreateObject(nameof(IKSolver)));
            using var transformer = Assert.IsType<RedBolt.Utility.RetargetAnimationsTransformer>(
                RedBolt.Core.Context.Instance.CreateObject(nameof(RedBolt.Utility.RetargetAnimationsTransformer)));
        }

        Assert.DoesNotContain(editorPlugins.Plugins,
            static plugin => plugin.Name == "IK.DefaultRetargetTransformer");
    }

    [Fact]
    public void IK_companion_contributes_retargeting_to_default_asset_pipeline()
    {
        var projectPath = Path.Combine(Path.GetTempPath(), "RedBoltIKPlugin-" + Guid.NewGuid().ToString("N"));
        var dataPath = Path.Combine(projectPath, "Data");
        var settingsPath = Path.Combine(projectPath, "Settings.json");
        Directory.CreateDirectory(dataPath);
        File.WriteAllText(Path.Combine(projectPath, "Project.json"), "{}");
        File.WriteAllText(Path.Combine(projectPath, "Cache.json"), "{}");
        File.WriteAllText(Path.Combine(projectPath, "ui.ini"), string.Empty);
        File.WriteAllText(settingsPath, "{}");
        using (var pipeline = new AssetPipeline())
            Assert.True(pipeline.SaveFile(new FileIdentifier(Path.Combine(dataPath, "Default.assetpipeline"))));

        var engine = _fixture.Context.GetSubsystem<Engine>()!;
        var previousPluginPaths = engine.Parameters.PluginPaths;
        var preservedResources = _fixture.Resources.AllResources.Values.ToArray();
        Project? project = null;
        try
        {
            var companionDirectory = Path.GetFullPath(Path.GetDirectoryName(typeof(IKEditorPlugin).Assembly.Location)!);
            engine.Parameters.PluginPaths = companionDirectory;
            project = new Project(projectPath, settingsPath, ProjectFlag.SingleProcess);

            using var pipeline = new AssetPipeline();
            Assert.True(pipeline.LoadFile(new FileIdentifier(Path.Combine(dataPath, "Default.assetpipeline"))));
            Assert.Contains(pipeline.GetTransformers(),
                static transformer => transformer is RedBolt.Utility.RetargetAnimationsTransformer);
            Assert.Empty(project.PluginManager.LoadedPlugins);
        }
        finally
        {
            engine.Parameters.PluginPaths = previousPluginPaths;
            if (project is not null)
            {
                project.Destroy();
                _fixture.Context.RemoveSubsystem<Project>();
                project.Dispose();
            }
            foreach (var resource in preservedResources)
                _fixture.Resources.AddManualResource(resource);
            Directory.Delete(projectPath, true);
        }
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("RedBolt.IK.Editor", true)]
    public void Standalone_host_loads_an_Editor_companion_only_on_request(string plugins, bool requested)
    {
        using var engine = new Engine();
        Assert.True(engine.Initialize(new EngineParameters
        {
            ApplicationName = "RedBolt.IK.Tests.Standalone",
            ConfigName = string.Empty,
            Headless = true,
            Plugins = plugins,
            PluginPaths = Path.GetDirectoryName(typeof(IKEditorPlugin).Assembly.Location)!,
        }));

        var manager = engine.Context.GetSubsystem<PluginManager>()!;
        Assert.Equal(requested, manager.GetPlugin("RedBolt.IK.Editor", true) is not null);
    }

    private readonly HeadlessEngineFixture _fixture;
}
