using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using BinkyLabs.OpenApi.Overlays.Cli;

using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;

using Xunit;

namespace BinkyLabs.OpenApi.Overlays.Cli.Tests;

public sealed class OverlayCliAppTests : IDisposable
{
    private const string jsonExtension = ".json";
    private const string yamlExtension = ".yaml";
    private readonly string _tempInputFileJson = Path.Join(Path.GetTempPath(), Guid.NewGuid() + jsonExtension);
    private readonly string _tempOverlayFileJson = Path.Join(Path.GetTempPath(), Guid.NewGuid() + jsonExtension);
    private readonly string _tempInvalidOverlayFileJson = Path.Join(Path.GetTempPath(), Guid.NewGuid() + jsonExtension);
    private readonly string _tempOutputFileJson = Path.Join(Path.GetTempPath(), Guid.NewGuid() + jsonExtension);

    private readonly string _tempInputFileYaml = Path.Join(Path.GetTempPath(), Guid.NewGuid() + yamlExtension);
    private readonly string _tempOverlayFileYaml = Path.Join(Path.GetTempPath(), Guid.NewGuid() + yamlExtension);
    private readonly string _tempOutputFileYaml = Path.Join(Path.GetTempPath(), Guid.NewGuid() + yamlExtension);
    private readonly string _tempNoMatchOverlayFileYaml = Path.Join(Path.GetTempPath(), Guid.NewGuid() + yamlExtension);

    private readonly string _validOpenApiJson =
        """
        {
            "openapi": "3.1.0",
            "info": {
                "title": "Test API",
                "version": "1.0.0",
                "description": "Test description"
            },
            "paths": {
                "/test": {
                    "get": {
                        "summary": "Test endpoint",
                        "responses": {
                            "200": {
                                "description": "OK"
                            }
                        }
                    }
                }
            }
        }
        """;

    private readonly string _validOpenApiYaml =
"""
openapi: 3.1.0
info:
  title: Test API
  version: 1.0.0
  description: Test description
paths:
  /test:
    get:
      summary: Test endpoint
      responses:
        '200':
          description: OK
""";

    private readonly string _validOverlayJson =
    """
    {
        "overlay": "1.0.0",
        "info": {
            "title": "Test Overlay",
            "version": "1.0.0"
        },
        "extends": "x-extends",
        "actions": [
            {
                "target": "$.info.description",
                "description": "Remove description",
                "remove": true
            }
        ],
        "x-custom-extension": {
            "someProperty": "someValue"
        }
    }
    """;

    private readonly string _validOverlayYaml =
"""
overlay: 1.0.0
info:
  title: Test Overlay
  version: 1.0.0
extends: x-extends
actions:
  - target: $.info.description
    description: Remove description
    remove: true
x-custom-extension:
  someProperty: someValue
""";

    private readonly string _noMatchOverlayYaml =
"""
overlay: 1.0.0
info:
  title: Overlay with a target that matches no node
  version: 1.0.0
actions:
  - target: $.paths['/does-not-exist']
    description: Target that matches no node
    remove: true
""";

    private readonly string _invalidOverlayJson =
    """
    {
        "overlay": "1.0.0"
    }
    """;

    public OverlayCliAppTests()
    {
        File.WriteAllText(_tempInputFileJson, _validOpenApiJson); // Minimal valid OpenAPI JSON
        File.WriteAllText(_tempOverlayFileJson, _validOverlayJson); // Minimal valid overlay
        File.WriteAllText(_tempInvalidOverlayFileJson, _invalidOverlayJson); // Invalid overlay missing required fields
        File.WriteAllText(_tempInputFileYaml, _validOpenApiYaml); // Minimal valid OpenAPI YAML
        File.WriteAllText(_tempOverlayFileYaml, _validOverlayYaml); // Minimal valid
        File.WriteAllText(_tempNoMatchOverlayFileYaml, _noMatchOverlayYaml); // Valid overlay whose target matches no node
    }

    public void Dispose()
    {
        if (File.Exists(_tempInputFileJson)) File.Delete(_tempInputFileJson);
        if (File.Exists(_tempOverlayFileJson)) File.Delete(_tempOverlayFileJson);
        if (File.Exists(_tempInvalidOverlayFileJson)) File.Delete(_tempInvalidOverlayFileJson);
        if (File.Exists(_tempOutputFileJson)) File.Delete(_tempOutputFileJson);
        if (File.Exists(_tempInputFileYaml)) File.Delete(_tempInputFileYaml);
        if (File.Exists(_tempOverlayFileYaml)) File.Delete(_tempOverlayFileYaml);
        if (File.Exists(_tempOutputFileYaml)) File.Delete(_tempOutputFileYaml);
        if (File.Exists(_tempNoMatchOverlayFileYaml)) File.Delete(_tempNoMatchOverlayFileYaml);
    }

    [Fact]
    public async Task RunAsync_WithArguments_ReturnsOK_Json()
    {
        var result = await OverlayCliApp.RunAsync(["apply", _tempInputFileJson, "--overlay", _tempOverlayFileJson, "-out", _tempOutputFileJson], TestContext.Current.CancellationToken);
        Assert.Equal(0, result);
        var (openApiDocument, diags) = await OpenApiDocument.LoadAsync(_tempOutputFileJson, token: TestContext.Current.CancellationToken);
        Assert.NotNull(openApiDocument);
        Assert.NotNull(diags);
        Assert.Empty(diags.Errors);
    }

    [Fact]
    public async Task RunAsync_WithArguments_ReturnsOK_Yaml()
    {
        var result = await OverlayCliApp.RunAsync(["apply", _tempInputFileYaml, "--overlay", _tempOverlayFileYaml, "-out", _tempOutputFileYaml], TestContext.Current.CancellationToken);
        Assert.Equal(0, result);
        // load output file and verify content
        var openApiReaderSettings = new OpenApiReaderSettings();
        openApiReaderSettings.AddYamlReader();
        var (openApiDocument, diags) = await OpenApiDocument.LoadAsync(_tempOutputFileYaml, settings: openApiReaderSettings, token: TestContext.Current.CancellationToken);
        Assert.NotNull(openApiDocument);
        Assert.NotNull(diags);
        Assert.Empty(diags.Errors);
    }

    [Fact]
    public async Task RunAsync_ValidateValidOverlay_ReturnsOK()
    {
        var result = await OverlayCliApp.RunAsync(["validate", _tempOverlayFileJson], TestContext.Current.CancellationToken);
        Assert.Equal(0, result);
    }

    [Fact]
    public async Task RunAsync_ValidateValidOverlayWithWarningsAsErrors_ReturnsOK()
    {
        var result = await OverlayCliApp.RunAsync(["validate", _tempOverlayFileYaml, "--warnings-as-errors"], TestContext.Current.CancellationToken);
        Assert.Equal(0, result);
    }

    [Fact]
    public async Task RunAsync_ValidateInvalidOverlay_ReturnsError()
    {
        var result = await OverlayCliApp.RunAsync(["validate", _tempInvalidOverlayFileJson], TestContext.Current.CancellationToken);
        Assert.Equal(1, result);
    }

    [Fact]
    public async Task RunAsync_MissingArguments_ReturnsError()
    {
        var result = await OverlayCliApp.RunAsync([], TestContext.Current.CancellationToken);
        Assert.Equal(1, result);
    }

    [Fact]
    public async Task RunAsync_WithForceOption_OverwritesExistingFile_Json()
    {
        // First run to create the output file
        var result1 = await OverlayCliApp.RunAsync(["apply", _tempInputFileJson, "--overlay", _tempOverlayFileJson, "-out", _tempOutputFileJson], TestContext.Current.CancellationToken);
        Assert.Equal(0, result1);
        Assert.True(File.Exists(_tempOutputFileJson));

        // Second run with --force to overwrite
        var result2 = await OverlayCliApp.RunAsync(["apply", _tempInputFileJson, "--overlay", _tempOverlayFileJson, "-out", _tempOutputFileJson, "--force"], TestContext.Current.CancellationToken);
        Assert.Equal(0, result2);
        var (openApiDocument, diags) = await OpenApiDocument.LoadAsync(_tempOutputFileJson, token: TestContext.Current.CancellationToken);
        Assert.NotNull(openApiDocument);
        Assert.NotNull(diags);
        Assert.Empty(diags.Errors);
    }

    [Fact]
    public async Task RunAsync_WithForceOption_ShortForm_OverwritesExistingFile_Json()
    {
        // First run to create the output file
        var result1 = await OverlayCliApp.RunAsync(["apply", _tempInputFileJson, "--overlay", _tempOverlayFileJson, "-out", _tempOutputFileJson], TestContext.Current.CancellationToken);
        Assert.Equal(0, result1);
        Assert.True(File.Exists(_tempOutputFileJson));

        // Second run with -f to overwrite
        var result2 = await OverlayCliApp.RunAsync(["apply", _tempInputFileJson, "--overlay", _tempOverlayFileJson, "-out", _tempOutputFileJson, "-f"], TestContext.Current.CancellationToken);
        Assert.Equal(0, result2);
        var (openApiDocument, diags) = await OpenApiDocument.LoadAsync(_tempOutputFileJson, token: TestContext.Current.CancellationToken);
        Assert.NotNull(openApiDocument);
        Assert.NotNull(diags);
        Assert.Empty(diags.Errors);
    }

    [Fact]
    public async Task RunAsync_WithForceOption_OverwritesExistingFile_Yaml()
    {
        // First run to create the output file
        var result1 = await OverlayCliApp.RunAsync(["apply", _tempInputFileYaml, "--overlay", _tempOverlayFileYaml, "-out", _tempOutputFileYaml], TestContext.Current.CancellationToken);
        Assert.Equal(0, result1);
        Assert.True(File.Exists(_tempOutputFileYaml));

        // Second run with --force to overwrite
        var result2 = await OverlayCliApp.RunAsync(["apply", _tempInputFileYaml, "--overlay", _tempOverlayFileYaml, "-out", _tempOutputFileYaml, "--force"], TestContext.Current.CancellationToken);
        Assert.Equal(0, result2);
        var openApiReaderSettings = new OpenApiReaderSettings();
        openApiReaderSettings.AddYamlReader();
        var (openApiDocument, diags) = await OpenApiDocument.LoadAsync(_tempOutputFileYaml, settings: openApiReaderSettings, token: TestContext.Current.CancellationToken);
        Assert.NotNull(openApiDocument);
        Assert.NotNull(diags);
        Assert.Empty(diags.Errors);
    }

    [Theory]
    [InlineData("apply")]
    [InlineData("apply-and-normalize")]
    public async Task RunAsync_StrictWithTargetMatchingNoNode_ReturnsErrorAndWritesNoOutput(string command)
    {
        var result = await OverlayCliApp.RunAsync([command, _tempInputFileYaml, "--overlay", _tempNoMatchOverlayFileYaml, "-out", _tempOutputFileYaml, "--force", "--strict"], TestContext.Current.CancellationToken);
        Assert.Equal(1, result);
        Assert.False(File.Exists(_tempOutputFileYaml));
    }

    [Theory]
    [InlineData("apply")]
    [InlineData("apply-and-normalize")]
    public async Task RunAsync_WithoutStrictWithTargetMatchingNoNode_ReturnsOK(string command)
    {
        var result = await OverlayCliApp.RunAsync([command, _tempInputFileYaml, "--overlay", _tempNoMatchOverlayFileYaml, "-out", _tempOutputFileYaml, "--force"], TestContext.Current.CancellationToken);
        Assert.Equal(0, result);
        Assert.True(File.Exists(_tempOutputFileYaml));
    }
}
