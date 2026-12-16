using System.Net;
using System.Text.Json.Nodes;

using BinkyLabs.OpenApi.Overlays.Reader;

using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;

namespace BinkyLabs.OpenApi.Overlays.Tests;

public sealed class OverlayApplyTests : IDisposable
{
    [Fact]
    public void ApplyToDocument_ShouldFailNoNode()
    {
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "Test Target",
                    Description = "Test Description",
                    Remove = true
                }
            ]
        };
        JsonNode? jsonNode = null;
        var overlayDiagnostic = new OverlayDiagnostic();
        Assert.Throws<ArgumentNullException>(() => overlayDocument.ApplyToDocument(jsonNode!, overlayDiagnostic));
    }
    [Fact]
    public void ApplyToDocument_ShouldFailNoDiagnostic()
    {
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "Test Target",
                    Description = "Test Description",
                    Remove = true
                }
            ]
        };
        var jsonNode = new JsonObject();
        OverlayDiagnostic? overlayDiagnostic = null;
        Assert.Throws<ArgumentNullException>(() => overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic!));
    }
    [Theory]
    [InlineData("$.values[?match(@, '.*[.]keyword')]")]
    [InlineData("$.values[?search(@, 'keyword')]")]
    [InlineData("$.values[?@ == 'a.keyword' || @ == 'b.keyword']")]
    public void ApplyToDocument_ShouldRemoveArrayItemsSelectedByAFilter(string target)
    {
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = target,
                    Description = "Test Description",
                    Remove = true
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["values"] = new JsonArray("a", "a.keyword", "b", "b.keyword", "c")
        };
        var overlayDiagnostic = new OverlayDiagnostic();
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);
        Assert.True(result, "ApplyToDocument should return true when actions are applied successfully.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Equal(["a", "b", "c"], jsonNode["values"]!.AsArray().Select(static v => v!.GetValue<string>()));
    }
    [Fact]
    public void ApplyToDocument_ShouldRemoveOnlyTheMatchedObjectsFromAnArray()
    {
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.items[?match(@.name, 'tmp.*')]",
                    Description = "Test Description",
                    Remove = true
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["items"] = new JsonArray(
                new JsonObject { ["name"] = "keep" },
                new JsonObject { ["name"] = "tmp1" },
                new JsonObject { ["name"] = "keep" },
                new JsonObject { ["name"] = "tmp2" })
        };
        var overlayDiagnostic = new OverlayDiagnostic();
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);
        Assert.True(result, "ApplyToDocument should return true when actions are applied successfully.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Equal(2, jsonNode["items"]!.AsArray().Count);
        Assert.All(jsonNode["items"]!.AsArray(), static item => Assert.Equal("keep", item!["name"]!.GetValue<string>()));
    }
    [Fact]
    public void ApplyToDocument_ShouldApplyTheActions()
    {
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.info.title",
                    Description = "Test Description",
                    Remove = true
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);
        Assert.True(result, "ApplyToDocument should return true when actions are applied successfully.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Null(jsonNode["info"]?["title"]);
    }

    [Fact]
    public void ApplyToDocument_ShouldAcceptTargetSelfMatchingAbsoluteExtends()
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri("https://example.com/openapi.yaml"));
        var jsonNode = CreateTargetDocument("https://example.com/openapi.yaml");
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Empty(overlayDiagnostic.Errors);
    }

    [Fact]
    public void ApplyToDocument_ShouldAcceptTargetSelfMatchingRelativeExtendsResolvedAgainstOverlaySelf()
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri("../openapi.yaml", UriKind.Relative),
            new Uri("https://example.com/overlays/overlay.yaml"));
        var jsonNode = CreateTargetDocument("https://example.com/openapi.yaml");
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Empty(overlayDiagnostic.Errors);
    }

    [Theory]
    [InlineData("openapi.yaml")]
    [InlineData("../openapi.yaml")]
    [InlineData("specifications/openapi.yaml")]
    public void ApplyToDocument_ShouldAcceptRelativeTargetSelfMatchingRelativeExtends(string relativeUri)
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri(relativeUri, UriKind.Relative));
        var jsonNode = CreateTargetDocument(relativeUri);
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Empty(overlayDiagnostic.Warnings);
    }

    [Fact]
    public void ApplyToDocument_ShouldAcceptRelativeTargetSelfMatchingExtendsResolvedAgainstRelativeOverlaySelf()
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri("../openapi.yaml", UriKind.Relative),
            new Uri("overlays/overlay.yaml", UriKind.Relative));
        overlayDocument.BaseUri = new Uri("https://example.com/root.yaml");
        var jsonNode = CreateTargetDocument("https://example.com/openapi.yaml");
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Empty(overlayDiagnostic.Warnings);
    }

    [Theory]
    [InlineData("overlays/overlay.yaml", "../openapi.yaml", "openapi.yaml")]
    [InlineData("overlays/overlay.yaml", "./nested/../openapi.yaml", "overlays/openapi.yaml")]
    [InlineData("../specs/overlays/overlay.yaml", "../openapi.yaml", "../specs/openapi.yaml")]
    [InlineData("overlays/overlay.yaml?version=1", "../openapi.yaml?version=2", "openapi.yaml?version=2")]
    [InlineData("/overlays/overlay.yaml", "../openapi.yaml", "/openapi.yaml")]
    [InlineData("overlays/overlay.yaml", "subdir/..", "overlays/")]
    [InlineData("overlays/overlay.yaml?version=1", "?version=2", "overlays/overlay.yaml?version=2")]
    public void ApplyToDocument_WithRelativeSelfAndExtends_ShouldAcceptNormalizedTargetSelf(
        string self, string extends, string targetSelf)
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri(extends, UriKind.Relative),
            new Uri(self, UriKind.Relative));
        var jsonNode = CreateTargetDocument(targetSelf);
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Empty(overlayDiagnostic.Warnings);
    }

    [Fact]
    public void ApplyToDocument_WithRelativeSelfAndExtends_ShouldWarnForDifferentTargetSelf()
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri("../openapi.yaml", UriKind.Relative),
            new Uri("../specs/overlays/overlay.yaml", UriKind.Relative));
        var jsonNode = CreateTargetDocument("specs/openapi.yaml");
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Equal("$self", Assert.Single(overlayDiagnostic.Warnings).Pointer);
    }

    [Fact]
    public async Task LoadFromStreamAsync_ShouldResolveRelativeExtendsAgainstBaseUri()
    {
        using var stream = CreateOverlayStream("openapi.yaml");
        var baseUri = new Uri("https://example.com/overlays/overlay.yaml");
        var readResult = await OverlayDocument.LoadFromStreamAsync(
            stream,
            baseUri: baseUri,
            cancellationToken: TestContext.Current.CancellationToken);
        var overlayDocument = Assert.IsType<OverlayDocument>(readResult.Document);
        var jsonNode = CreateTargetDocument("https://example.com/overlays/openapi.yaml");
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Empty(overlayDiagnostic.Warnings);
    }

    [Fact]
    public async Task LoadFromStreamAsync_ShouldRejectRelativeBaseUri()
    {
        using var stream = CreateOverlayStream("openapi.yaml");

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => OverlayDocument.LoadFromStreamAsync(
                stream,
                baseUri: new Uri("overlays/overlay.yaml", UriKind.Relative),
                cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("baseUri", exception.ParamName);
    }

    [Fact]
    public void ApplyToDocument_ShouldRejectRelativeBaseUriDuringTargetSelfValidation()
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri("openapi.yaml", UriKind.Relative));
        overlayDocument.BaseUri = new Uri("overlays/overlay.yaml", UriKind.Relative);
        var jsonNode = CreateTargetDocument("https://example.com/openapi.yaml");
        var overlayDiagnostic = new OverlayDiagnostic();

        var exception = Assert.Throws<ArgumentException>(
            () => overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic));

        Assert.Equal("BaseUri", exception.ParamName);
    }

    [Fact]
    public async Task LoadFromUrlAsync_ShouldResolveRelativeExtendsAgainstFilePath()
    {
        var overlayPath = Path.ChangeExtension(Path.GetTempFileName(), ".json");
        try
        {
            await File.WriteAllTextAsync(
                overlayPath,
                CreateOverlayJson("openapi.yaml"),
                TestContext.Current.CancellationToken);
            var readResult = await OverlayDocument.LoadFromUrlAsync(
                overlayPath,
                token: TestContext.Current.CancellationToken);
            var overlayDocument = Assert.IsType<OverlayDocument>(readResult.Document);
            var overlayUri = new Uri(Path.GetFullPath(overlayPath), UriKind.Absolute);
            var targetUri = new Uri(overlayUri, "openapi.yaml");
            var jsonNode = CreateTargetDocument(targetUri.AbsoluteUri);
            var overlayDiagnostic = new OverlayDiagnostic();

            var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

            Assert.True(result);
            Assert.Empty(overlayDiagnostic.Warnings);
        }
        finally
        {
            File.Delete(overlayPath);
        }
    }

    [Fact]
    public void ApplyToDocument_ShouldReportTargetSelfNotMatchingExtends()
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri("https://example.com/openapi.yaml"));
        var jsonNode = CreateTargetDocument("https://example.com/other.yaml");
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        var error = Assert.Single(overlayDiagnostic.Warnings);
        Assert.Equal("$self", error.Pointer);
        Assert.Equal(
            "The target document's self URI 'https://example.com/other.yaml' does not match one of the resolved extends URIs 'https://example.com/openapi.yaml'.",
            error.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://[invalid")]
    public void ApplyToDocument_ShouldSkipTargetSelfValidationWhenSelfIsMissingOrInvalid(string? targetSelf)
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri("https://example.com/openapi.yaml"));
        var jsonNode = CreateTargetDocument(targetSelf);
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Empty(overlayDiagnostic.Errors);
    }

    [Fact]
    public void ApplyToDocument_ShouldSkipTargetSelfValidationWhenSelfIsNotAString()
    {
        var overlayDocument = CreateOverlayDocument(
            new Uri("https://example.com/openapi.yaml"));
        var jsonNode = CreateTargetDocument(null);
        jsonNode["$self"] = 42;
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Empty(overlayDiagnostic.Errors);
    }

    [Fact]
    public void ApplyToDocument_ShouldSkipTargetSelfValidationWhenExtendsIsMissing()
    {
        var overlayDocument = CreateOverlayDocument();
        var jsonNode = CreateTargetDocument("https://example.com/openapi.yaml");
        var overlayDiagnostic = new OverlayDiagnostic();

        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        Assert.True(result);
        Assert.Empty(overlayDiagnostic.Errors);
    }

    [Fact]
    public async Task ShouldApplyTheOverlayToAnOpenApiDocumentFromYaml()
    {
        var yamlDocument =
        """
        openapi: 3.1.0
        info:
          title: Test API
          version: 1.0.0
          randomProperty: randomValue
        paths:
          /test:
            get:
              summary: Test endpoint
              responses:
                '200':
                  description: OK
        """;
        var documentStream = new MemoryStream();
        using var writer = new StreamWriter(documentStream, leaveOpen: true);
        await writer.WriteAsync(yamlDocument);
        await writer.FlushAsync(TestContext.Current.CancellationToken);
        documentStream.Seek(0, SeekOrigin.Begin);
        var overlayDocument = new OverlayDocument
        {
            Info = new OverlayInfo
            {
                Title = "Test Overlay",
                Version = "1.0.0"
            },
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.info.randomProperty",
                    Description = "Remove randomProperty",
                    Remove = true
                },
                new OverlayAction
                {
                    Target = "$.paths['/test'].get",
                    Description = "Update summary",
                    Update = new JsonObject
                    {
                        ["summary"] = "Updated summary"
                    }
                }
            ]
        };

        var tempUri = new Uri("http://example.com/overlay.yaml");
        var (document, overlayDiagnostic, openApiDiagnostic, result) = await overlayDocument.ApplyToDocumentStreamAndLoadAsync(documentStream, tempUri, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result, "Overlay application should succeed.");
        Assert.NotNull(document);
        Assert.NotNull(overlayDiagnostic);
        Assert.NotNull(openApiDiagnostic);
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Empty(openApiDiagnostic.Errors);
        Assert.Null(document.Info.Extensions); // Title should be removed
        Assert.Equal("Updated summary", document.Paths["/test"]?.Operations?[HttpMethod.Get].Summary); // Summary should be updated
    }
    [Fact]
    public async Task ShouldApplyTheOverlayToAnOpenApiDocumentFromJson()
    {
        var json =
        """
        {
            "openapi": "3.1.0",
            "info": {
                "title": "Test API",
                "version": "1.0.0",
                "randomProperty": "randomValue"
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
        var documentStream = new MemoryStream();
        using var writer = new StreamWriter(documentStream, leaveOpen: true);
        await writer.WriteAsync(json);
        await writer.FlushAsync(TestContext.Current.CancellationToken);
        documentStream.Seek(0, SeekOrigin.Begin);
        var overlayDocument = new OverlayDocument
        {
            Info = new OverlayInfo
            {
                Title = "Test Overlay",
                Version = "1.0.0"
            },
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.info.randomProperty",
                    Description = "Remove randomProperty",
                    Remove = true
                },
                new OverlayAction
                {
                    Target = "$.paths['/test'].get",
                    Description = "Update summary",
                    Update = new JsonObject
                    {
                        ["summary"] = "Updated summary"
                    }
                }
            ]
        };

        var tempUri = new Uri("http://example.com/overlay.yaml");
        var (document, overlayDiagnostic, openApiDiagnostic, result) = await overlayDocument.ApplyToDocumentStreamAndLoadAsync(documentStream, tempUri, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result, "Overlay application should succeed.");
        Assert.NotNull(document);
        Assert.NotNull(overlayDiagnostic);
        Assert.NotNull(openApiDiagnostic);
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Empty(openApiDiagnostic.Errors);
        Assert.Null(document.Info.Extensions); // Title should be removed
        Assert.Equal("Updated summary", document.Paths["/test"]?.Operations?[HttpMethod.Get].Summary); // Summary should be updated
    }
    private readonly string _tempFilePath = Path.ChangeExtension(Path.GetTempFileName(), ".json");
    [Fact]
    public async Task ApplyToDocumentAsync_WithRelativePath_ShouldSucceed()
    {
        // Arrange
        var openApiDocument = """
        {
            "openapi": "3.0.1",
            "info": {
                "title": "Test API",
                "version": "1.0.0"
            },
            "paths": {
                "/test": {
                    "get": {
                        "summary": "Original summary",
                        "responses": {
                            "200": {
                                "description": "Success"
                            }
                        }
                    }
                }
            }
        }
        """;

        var overlayDocument = new OverlayDocument
        {
            Info = new OverlayInfo { Title = "Test Overlay", Version = "1.0.0" },
            Actions = new List<IOverlayAction>
            {
                new OverlayAction
                {
                    Target = "$.paths['/test'].get",
                    Description = "Update summary",
                    Update = new JsonObject
                    {
                        ["summary"] = "Updated summary"
                    }
                }
            }
        };

        // Create a temporary file with a relative path
        await File.WriteAllTextAsync(_tempFilePath, openApiDocument, TestContext.Current.CancellationToken);

        // Act
        var (document, overlayDiagnostic, openApiDiagnostic, result) = await overlayDocument.ApplyToDocumentAndLoadAsync(_tempFilePath, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result, "Overlay application should succeed.");
        Assert.NotNull(document);
        Assert.NotNull(overlayDiagnostic);
        Assert.NotNull(openApiDiagnostic);
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Empty(openApiDiagnostic.Errors);
        Assert.Equal("Updated summary", document.Paths["/test"]?.Operations?.Values?.FirstOrDefault()?.Summary);
    }

    [Fact]
    public async Task ApplyToDocumentAsync_WithRelativeTarget_ShouldResolveAgainstBaseUri()
    {
        var targetUri = new Uri("https://example.com/overlays/target.json");
        var handler = new TestHttpMessageHandler(request =>
        {
            Assert.Equal(targetUri, request.RequestUri);
            return CreateTargetResponse();
        });
        using var httpClient = new HttpClient(handler);
        var overlayDocument = CreateOverlayDocument();
        overlayDocument.BaseUri = new Uri("https://example.com/overlays/overlay.json");

        var result = await overlayDocument.ApplyToDocumentAsync(
            "target.json",
            readerSettings: new OverlayReaderSettings { HttpClient = httpClient },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccessful);
        Assert.Empty(result.Diagnostic.Errors);
        Assert.Equal("Updated description", result.Document?["info"]?["description"]?.GetValue<string>());
        Assert.Equal([targetUri], handler.RequestUris);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApplyToDocumentAsync_WithFileUriTarget_ShouldLoadLocalFile(bool explicitFileUri)
    {
        var directory = Directory.CreateTempSubdirectory("overlay-target-");
        try
        {
            var overlayPath = Path.Combine(directory.FullName, "overlay.json");
            var targetPath = Path.Combine(directory.FullName, "target file.json");
            await File.WriteAllTextAsync(
                overlayPath,
                CreateOverlayJson("target file.json"),
                TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(
                targetPath,
                CreateTargetDocument(null).ToJsonString(),
                TestContext.Current.CancellationToken);
            var readResult = await OverlayDocument.LoadFromUrlAsync(
                overlayPath,
                token: TestContext.Current.CancellationToken);
            var overlayDocument = Assert.IsType<OverlayDocument>(readResult.Document);

            var result = explicitFileUri
                ? await overlayDocument.ApplyToDocumentAsync(
                    new Uri(targetPath).AbsoluteUri,
                    cancellationToken: TestContext.Current.CancellationToken)
                : await overlayDocument.ApplyToExtendedDocumentAsync(
                    cancellationToken: TestContext.Current.CancellationToken);

            Assert.True(result.IsSuccessful);
            Assert.Empty(result.Diagnostic.Errors);
            Assert.Equal("Updated description", result.Document?["info"]?["description"]?.GetValue<string>());
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task ApplyToDocumentAsync_WithSelfAndBaseUri_ShouldResolveAgainstSelf()
    {
        var baseTargetUri = new Uri("https://cdn.example.com/overlays/target.json");
        var selfTargetUri = new Uri("https://example.com/overlays/target.json");
        var handler = new TestHttpMessageHandler(request =>
            request.RequestUri == baseTargetUri
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : CreateTargetResponse());
        using var httpClient = new HttpClient(handler);
        var overlayDocument = CreateOverlayDocument(self: new Uri("https://example.com/overlays/overlay.json"));
        overlayDocument.BaseUri = new Uri("https://cdn.example.com/overlays/overlay.json");

        var result = await overlayDocument.ApplyToDocumentAsync(
            "target.json",
            readerSettings: new OverlayReaderSettings { HttpClient = httpClient },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccessful);
        Assert.Empty(result.Diagnostic.Errors);
        Assert.Equal("Updated description", result.Document?["info"]?["description"]?.GetValue<string>());
        Assert.Equal([selfTargetUri], handler.RequestUris);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ApplyAndLoad_WithRelativeHttpTarget_ShouldResolveExternalReferences(bool useExtends, bool useSelf)
    {
        var targetUri = new Uri(useSelf
            ? "https://canonical.example.com/openapi.json"
            : "https://example.com/openapi.json");
        var handler = new TestHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(TargetDocumentWithExternalSchemaReference, System.Text.Encoding.UTF8, "application/json")
        });
        using var httpClient = new HttpClient(handler);
        var settings = new OverlayReaderSettings { HttpClient = httpClient };
        var overlayDocument = CreateOverlayDocument(
            new Uri("../openapi.json", UriKind.Relative),
            useSelf ? new Uri("https://canonical.example.com/overlays/overlay.json") : null);
        overlayDocument.BaseUri = new Uri("https://example.com/overlays/overlay.json");

        var result = useExtends
            ? await overlayDocument.ApplyToExtendedDocumentAndLoadAsync(
                readerSettings: settings,
                cancellationToken: TestContext.Current.CancellationToken)
            : await overlayDocument.ApplyToDocumentAndLoadAsync(
                "../openapi.json",
                readerSettings: settings,
                cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccessful);
        Assert.Empty(result.Diagnostic.Errors);
        Assert.NotNull(result.Document);
        AssertExternalSchemaReferenceResolves(result.Document, targetUri);
        Assert.Equal([targetUri], handler.RequestUris);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApplyAndLoad_WithRelativeFileTarget_ShouldResolveExternalReferences(bool useExtends)
    {
        var directory = Directory.CreateTempSubdirectory("overlay-references-");
        try
        {
            var targetPath = Path.Combine(directory.FullName, "openapi.json");
            await File.WriteAllTextAsync(targetPath, TargetDocumentWithExternalSchemaReference, TestContext.Current.CancellationToken);
            var overlayDocument = CreateOverlayDocument(new Uri("openapi.json", UriKind.Relative));
            overlayDocument.BaseUri = new Uri(Path.Combine(directory.FullName, "overlay.json"));

            var result = useExtends
                ? await overlayDocument.ApplyToExtendedDocumentAndLoadAsync(cancellationToken: TestContext.Current.CancellationToken)
                : await overlayDocument.ApplyToDocumentAndLoadAsync("openapi.json", cancellationToken: TestContext.Current.CancellationToken);

            Assert.True(result.IsSuccessful);
            Assert.Empty(result.Diagnostic.Errors);
            Assert.NotNull(result.Document);
            AssertExternalSchemaReferenceResolves(result.Document, new Uri(targetPath));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApplyAndLoad_WhenHttpCandidateFails_ShouldUseLocalFallbackForExternalReferences(bool useExtends)
    {
        var targetPath = Path.Join(AppContext.BaseDirectory, $"fallback-{Guid.NewGuid():N}.json");
        var relativePath = Path.GetRelativePath(Environment.CurrentDirectory, targetPath);
        try
        {
            await File.WriteAllTextAsync(targetPath, TargetDocumentWithExternalSchemaReference, TestContext.Current.CancellationToken);
            var handler = new TestHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
            using var httpClient = new HttpClient(handler);
            var settings = new OverlayReaderSettings { HttpClient = httpClient };
            var overlayDocument = CreateOverlayDocument(new Uri(relativePath, UriKind.Relative));
            overlayDocument.BaseUri = new Uri("https://example.com/overlays/overlay.json");

            var result = useExtends
                ? await overlayDocument.ApplyToExtendedDocumentAndLoadAsync(
                    readerSettings: settings,
                    cancellationToken: TestContext.Current.CancellationToken)
                : await overlayDocument.ApplyToDocumentAndLoadAsync(
                    relativePath,
                    readerSettings: settings,
                    cancellationToken: TestContext.Current.CancellationToken);

            Assert.True(result.IsSuccessful);
            Assert.Empty(result.Diagnostic.Errors);
            Assert.NotNull(result.Document);
            AssertExternalSchemaReferenceResolves(result.Document, new Uri(targetPath));
            Assert.Equal([new Uri(overlayDocument.BaseUri, relativePath)], handler.RequestUris);
        }
        finally
        {
            File.Delete(targetPath);
        }
    }

    [Fact]
    public async Task ApplyToDocumentAsync_WithRelativeSelf_ShouldResolveSelfAgainstBaseUri()
    {
        var targetUri = new Uri("https://example.com/overlays/target.json");
        var handler = new TestHttpMessageHandler(request =>
        {
            Assert.Equal(targetUri, request.RequestUri);
            return CreateTargetResponse();
        });
        using var httpClient = new HttpClient(handler);
        var overlayDocument = CreateOverlayDocument(self: new Uri("overlays/overlay.json", UriKind.Relative));
        overlayDocument.BaseUri = new Uri("https://example.com/root.json");

        var result = await overlayDocument.ApplyToDocumentAsync(
            "target.json",
            readerSettings: new OverlayReaderSettings { HttpClient = httpClient },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccessful);
        Assert.Empty(result.Diagnostic.Errors);
        Assert.Equal("Updated description", result.Document?["info"]?["description"]?.GetValue<string>());
        Assert.Equal([targetUri], handler.RequestUris);
    }

    [Fact]
    public async Task ApplyToDocumentAsync_WhenNoTargetCandidateExists_ShouldThrowFileNotFoundException()
    {
        var overlayDocument = CreateOverlayDocument();
        var missingTarget = $"missing-{Guid.NewGuid():N}.json";

        var exception = await Assert.ThrowsAsync<FileNotFoundException>(
            () => overlayDocument.ApplyToDocumentAsync(
                missingTarget,
                cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains(missingTarget, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false, "self")]
    [InlineData(true, true, "self")]
    [InlineData(false, true, "fallback")]
    public async Task ApplyToExtendedDocumentAsync_WithRelativeSelfAndNoBaseUri_ShouldPreferSelfTarget(
        bool selfTargetExists, bool fallbackExists, string expectedSource)
    {
        var directory = Directory.CreateDirectory(Path.Join(AppContext.BaseDirectory, $"relative-self-{Guid.NewGuid():N}"));
        var targetName = $"target-{Guid.NewGuid():N}.json";
        var fallbackPath = Path.Join(Environment.CurrentDirectory, targetName);
        try
        {
            var overlayDirectory = Directory.CreateDirectory(Path.Join(directory.FullName, "overlays"));
            var targetDocument = CreateTargetDocument(null);
            if (selfTargetExists)
            {
                targetDocument["source"] = "self";
                await File.WriteAllTextAsync(
                    Path.Join(overlayDirectory.FullName, targetName),
                    targetDocument.ToJsonString(),
                    TestContext.Current.CancellationToken);
            }
            if (fallbackExists)
            {
                targetDocument["source"] = "fallback";
                await File.WriteAllTextAsync(fallbackPath, targetDocument.ToJsonString(), TestContext.Current.CancellationToken);
            }
            var overlayNode = Assert.IsType<JsonObject>(JsonNode.Parse(CreateOverlayJson(targetName)));
            overlayNode["$self"] = Path.GetRelativePath(
                Environment.CurrentDirectory,
                Path.Join(overlayDirectory.FullName, "overlay.json")).Replace(Path.DirectorySeparatorChar, '/');
            var readResult = await OverlayDocument.ParseAsync(
                overlayNode.ToJsonString(),
                cancellationToken: TestContext.Current.CancellationToken);
            var overlayDocument = Assert.IsType<OverlayDocument>(readResult.Document);
            Assert.Null(overlayDocument.BaseUri);

            var result = await overlayDocument.ApplyToExtendedDocumentAsync(cancellationToken: TestContext.Current.CancellationToken);

            Assert.True(result.IsSuccessful);
            Assert.Empty(result.Diagnostic.Errors);
            Assert.Equal(expectedSource, result.Document?["source"]?.GetValue<string>());
            Assert.Equal("Updated description", result.Document?["info"]?["description"]?.GetValue<string>());
        }
        finally
        {
            File.Delete(fallbackPath);
            directory.Delete(true);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\r\n")]
    [InlineData("\u00a0")]
    public async Task ApplyToDocumentAsync_WithEmptyOrWhitespaceTarget_ShouldRejectArgument(string documentPathOrUri)
    {
        var overlayDocument = CreateOverlayDocument();

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => overlayDocument.ApplyToDocumentAsync(
                documentPathOrUri,
                cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("documentPathOrUri", exception.ParamName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApplyToDocumentAsync_WhenHttpCandidateIsCanceled_ShouldNotTryFallback(bool taskCanceled)
    {
        var target = $"missing-{Guid.NewGuid():N}.json";
        var targetUri = new Uri($"https://example.com/overlays/{target}");
        OperationCanceledException cancellation = taskCanceled
            ? new TaskCanceledException("The target request was canceled.")
            : new OperationCanceledException("The target request was canceled.");
        var handler = new TestHttpMessageHandler(_ => throw cancellation);
        using var httpClient = new HttpClient(handler);
        var overlayDocument = CreateOverlayDocument();
        overlayDocument.BaseUri = new Uri("https://example.com/overlays/overlay.json");

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => overlayDocument.ApplyToDocumentAsync(
                target,
                readerSettings: new OverlayReaderSettings { HttpClient = httpClient },
                cancellationToken: TestContext.Current.CancellationToken));

        Assert.Same(cancellation, exception);
        Assert.Equal([targetUri], handler.RequestUris);
    }

    [Fact]
    public async Task ApplyToDocumentAsync_ContinuesToTheNextActionWhenOneFails()
    {
        // Arrange
        var openApiDocument = """
        {
            "openapi": "3.0.1",
            "info": {
                "title": "Test API",
                "version": "1.0.0"
            },
            "paths": {
                "/test": {
                    "get": {
                        "summary": "Original summary",
                        "responses": {
                            "200": {
                                "description": "Success"
                            }
                        }
                    }
                }
            }
        }
        """;

        // Create a temporary file with a relative path
        await File.WriteAllTextAsync(_tempFilePath, openApiDocument, TestContext.Current.CancellationToken);

        var overlayDocument = new OverlayDocument
        {
            Info = new OverlayInfo { Title = "Test Overlay", Version = "1.0.0" },
            Actions = new List<IOverlayAction>
            {
                new OverlayAction
                {
                    Target = "$$$$.paths['/nonexistent'].get",
                    Description = "This action will fail",
                    Update = new JsonObject
                    {
                        ["summary"] = "Should not be applied"
                    }
                },
                new OverlayAction
                {
                    Target = "$.paths['/test'].get",
                    Description = "Update summary",
                    Update = new JsonObject
                    {
                        ["summary"] = "Updated summary"
                    }
                }
            }
        };

        // Act
        var (document, overlayDiagnostic, openApiDiagnostic, result) = await overlayDocument.ApplyToDocumentAndLoadAsync(_tempFilePath, cancellationToken: TestContext.Current.CancellationToken);
        // Assert
        Assert.False(result, "Overlay application should fail.");
        Assert.NotNull(document);
        Assert.NotNull(overlayDiagnostic);
        Assert.NotNull(openApiDiagnostic);
        Assert.Single(overlayDiagnostic.Errors);
        Assert.Empty(openApiDiagnostic.Errors);
        Assert.Equal("Updated summary", document.Paths["/test"]?.Operations?.Values?.FirstOrDefault()?.Summary);
    }
    [Fact]
    public async Task UpdatesExistingArrayAppendsEntries()
    {
        // Given
        // Arrange
        var openApiDocument = """
        {
            "openapi": "3.0.1",
            "info": {
                "title": "Test API",
                "version": "1.0.0"
            },
            "paths": {
                "/test": {
                    "get": {
                        "summary": "Original summary",
                        "responses": {
                            "200": {
                                "description": "Success"
                            }
                        },
                        "tags": ["foo"]
                    }
                }
            }
        }
        """;

        // Create a temporary file with a relative path
        await File.WriteAllTextAsync(_tempFilePath, openApiDocument, TestContext.Current.CancellationToken);
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.paths['/test'].get",
                    Description = "Append to existing array",
                    Update = new JsonObject
                    {
                        ["tags"] = new JsonArray("bar", "buzz")
                    }
                }
            ]
        };

        // When
        var (document, overlayDiagnostic, openApiDiagnostic, result) = await overlayDocument.ApplyToDocumentAndLoadAsync(_tempFilePath, cancellationToken: TestContext.Current.CancellationToken);

        // Then
        Assert.True(result, "Overlay application should succeed.");
        Assert.NotNull(document);
        Assert.NotNull(overlayDiagnostic);
        Assert.NotNull(openApiDiagnostic);
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Empty(openApiDiagnostic.Errors);
        var tags = document.Paths["/test"]?.Operations?[HttpMethod.Get].Tags;
        Assert.NotNull(tags);
        Assert.Equal(3, tags.Count);
        var tagsAsArray = tags.Select(t => t.Name).ToArray();
        Assert.Contains("foo", tagsAsArray);
        Assert.Contains("bar", tagsAsArray);
        Assert.Contains("buzz", tagsAsArray);
    }
    [Fact]
    public void ApplyToDocument_ShouldWarnWhenRemoveTargetMatchesZeroNodes()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.paths['/nonexistent'].get",
                    Description = "Remove non-existent path",
                    Remove = true
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            },
            ["paths"] = new JsonObject
            {
                ["/test"] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["summary"] = "Test endpoint"
                    }
                }
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.True(result, "ApplyToDocument should return true even when no nodes match.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Single(overlayDiagnostic.Warnings);
        Assert.Contains("Target '$.paths['/nonexistent'].get' matched 0 nodes", overlayDiagnostic.Warnings[0].Message);
    }

    [Fact]
    public void ApplyToDocument_ShouldWarnWhenUpdateTargetMatchesZeroNodes()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.info.nonexistentField",
                    Description = "Update non-existent field",
                    Update = new JsonObject
                    {
                        ["value"] = "test"
                    }
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.True(result, "ApplyToDocument should return true even when no nodes match.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Single(overlayDiagnostic.Warnings);
        Assert.Contains("Target '$.info.nonexistentField' matched 0 nodes", overlayDiagnostic.Warnings[0].Message);
    }

    [Fact]
    public void ApplyToDocument_ShouldWarnWhenCopyTargetMatchesZeroNodes()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.paths['/nonexistent'].get",
                    Description = "Copy from non-existent path",
                    Copy = "$.info.title"
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            },
            ["paths"] = new JsonObject
            {
                ["/test"] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["summary"] = "Test endpoint"
                    }
                }
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.True(result, "ApplyToDocument should return true even when no nodes match.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Single(overlayDiagnostic.Warnings);
        Assert.Contains("Target '$.paths['/nonexistent'].get' matched 0 nodes", overlayDiagnostic.Warnings[0].Message);
    }

    [Fact]
    public void ApplyToDocument_ShouldNotWarnWhenTargetMatchesNodes()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.info",
                    Description = "Update existing info object",
                    Update = new JsonObject
                    {
                        ["description"] = "Updated Description"
                    }
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.True(result, "ApplyToDocument should return true when nodes match.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Empty(overlayDiagnostic.Warnings);
    }

    [Fact]
    public void ApplyToDocument_ShouldWarnForZeroMatchesAndSucceedForOthers()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.info.nonexistent",
                    Description = "Update non-existent field",
                    Update = new JsonObject
                    {
                        ["value"] = "test"
                    }
                },
                new OverlayAction
                {
                    Target = "$.info",
                    Description = "Update existing field",
                    Update = new JsonObject
                    {
                        ["description"] = "Updated Description"
                    }
                },
                new OverlayAction
                {
                    Target = "$.paths.nonexistent",
                    Description = "Remove non-existent path",
                    Remove = true
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.True(result, "ApplyToDocument should return true overall.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Equal(2, overlayDiagnostic.Warnings.Count);
        Assert.Contains("Target '$.info.nonexistent' matched 0 nodes", overlayDiagnostic.Warnings[0].Message);
        Assert.Contains("Target '$.paths.nonexistent' matched 0 nodes", overlayDiagnostic.Warnings[1].Message);
        // Verify the successful action was applied
        Assert.Equal("Updated Description", jsonNode["info"]?["description"]?.ToString());
    }
    [Fact]
    public void ApplyToDocument_StrictMode_ShouldErrorWhenRemoveTargetMatchesZeroNodes()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.paths['/nonexistent'].get",
                    Description = "Remove non-existent path",
                    Remove = true
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            },
            ["paths"] = new JsonObject
            {
                ["/test"] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["summary"] = "Test endpoint"
                    }
                }
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic, strict: true);

        // Assert
        Assert.False(result, "ApplyToDocument should return false in strict mode when no nodes match.");
        Assert.Single(overlayDiagnostic.Errors);
        Assert.Contains("Target '$.paths['/nonexistent'].get' matched 0 nodes", overlayDiagnostic.Errors[0].Message);
        Assert.Empty(overlayDiagnostic.Warnings);
    }

    [Fact]
    public void ApplyToDocument_StrictMode_ShouldErrorWhenUpdateTargetMatchesZeroNodes()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.info.nonexistentField",
                    Description = "Update non-existent field",
                    Update = new JsonObject
                    {
                        ["value"] = "test"
                    }
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic, strict: true);

        // Assert
        Assert.False(result, "ApplyToDocument should return false in strict mode when no nodes match.");
        Assert.Single(overlayDiagnostic.Errors);
        Assert.Contains("Target '$.info.nonexistentField' matched 0 nodes", overlayDiagnostic.Errors[0].Message);
        Assert.Empty(overlayDiagnostic.Warnings);
    }

    [Fact]
    public void ApplyToDocument_StrictMode_ShouldErrorWhenCopyTargetMatchesZeroNodes()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.paths['/nonexistent'].get",
                    Description = "Copy from non-existent path",
                    Copy = "$.info.title"
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            },
            ["paths"] = new JsonObject
            {
                ["/test"] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["summary"] = "Test endpoint"
                    }
                }
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic, strict: true);

        // Assert
        Assert.False(result, "ApplyToDocument should return false in strict mode when no nodes match.");
        Assert.Single(overlayDiagnostic.Errors);
        Assert.Contains("Target '$.paths['/nonexistent'].get' matched 0 nodes", overlayDiagnostic.Errors[0].Message);
        Assert.Empty(overlayDiagnostic.Warnings);
    }

    [Fact]
    public void ApplyToDocument_StrictModeDisabled_ShouldWarnWhenTargetMatchesZeroNodes()
    {
        // Arrange - same scenario as strict mode, but with strict=false (default)
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.paths['/nonexistent'].get",
                    Description = "Remove non-existent path",
                    Remove = true
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            },
            ["paths"] = new JsonObject
            {
                ["/test"] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["summary"] = "Test endpoint"
                    }
                }
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic, strict: false);

        // Assert
        Assert.True(result, "ApplyToDocument should return true when strict mode is disabled.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Single(overlayDiagnostic.Warnings);
        Assert.Contains("Target '$.paths['/nonexistent'].get' matched 0 nodes", overlayDiagnostic.Warnings[0].Message);
    }

    [Fact]
    public void ApplyToDocument_StrictMode_ShouldStopAtFirstErrorButContinueOtherActions()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.info.nonexistent",
                    Description = "Update non-existent field",
                    Update = new JsonObject
                    {
                        ["value"] = "test"
                    }
                },
                new OverlayAction
                {
                    Target = "$.info",
                    Description = "Update existing field",
                    Update = new JsonObject
                    {
                        ["description"] = "Updated Description"
                    }
                },
                new OverlayAction
                {
                    Target = "$.paths.nonexistent",
                    Description = "Remove non-existent path",
                    Remove = true
                }
            ]
        };
        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test Title",
                ["version"] = "1.0.0"
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic, strict: true);

        // Assert
        Assert.False(result, "ApplyToDocument should return false in strict mode when any action has zero matches.");
        Assert.Equal(2, overlayDiagnostic.Errors.Count);
        Assert.Contains("Target '$.info.nonexistent' matched 0 nodes", overlayDiagnostic.Errors[0].Message);
        Assert.Contains("Target '$.paths.nonexistent' matched 0 nodes", overlayDiagnostic.Errors[1].Message);
        Assert.Empty(overlayDiagnostic.Warnings);
        // Verify the successful action was still applied
        Assert.Equal("Updated Description", jsonNode["info"]?["description"]?.ToString());
    }

    [Fact]
    public void ApplyToDocument_WithReusableActionReference_ShouldResolveAndApplyAction()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Components = new OverlayComponents
            {
                Actions = new Dictionary<string, OverlayReusableAction>(StringComparer.Ordinal)
                {
                    ["setServerDescription"] = new OverlayReusableAction
                    {
                        Fields = new OverlayAction
                        {
                            Update = new JsonObject
                            {
                                ["description"] = "us-server"
                            }
                        }
                    }
                }
            }
        };
        overlayDocument.Actions =
        [
            new OverlayReusableActionReference("setServerDescription", overlayDocument)
            {
                Reference = new OverlayReusableActionReferenceItem("setServerDescription", overlayDocument)
                {
                    Target = "$.servers[0]"
                }
            }
        ];

        var jsonNode = new JsonObject
        {
            ["servers"] = new JsonArray
            {
                new JsonObject
                {
                    ["url"] = "https://example.com"
                }
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.True(result, "ApplyToDocument should return true when reusable action reference resolves.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Empty(overlayDiagnostic.Warnings);
        Assert.Equal("us-server", jsonNode["servers"]?[0]?["description"]?.ToString());
    }

    [Fact]
    public void ApplyToDocument_WithReusableActionReferenceMissingTarget_ShouldReturnFalseAndAddDiagnostic()
    {
        // Arrange
        var overlayDocument = new OverlayDocument();
        overlayDocument.Components = new OverlayComponents
        {
            Actions = new Dictionary<string, OverlayReusableAction>(StringComparer.Ordinal)
            {
                ["setServerDescription"] = new OverlayReusableAction
                {
                    Fields = new OverlayAction
                    {
                        Update = new JsonObject
                        {
                            ["description"] = "value"
                        }
                    }
                }
            }
        };
        overlayDocument.Actions =
        [
            new OverlayReusableActionReference("setServerDescription", overlayDocument)
            {
                Reference = new OverlayReusableActionReferenceItem("setServerDescription", overlayDocument)
            }
        ];

        var jsonNode = new JsonObject
        {
            ["servers"] = new JsonArray
            {
                new JsonObject
                {
                    ["url"] = "https://example.com"
                }
            }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.False(result, "ApplyToDocument should return false when reusable action reference is missing target.");
        Assert.Single(overlayDiagnostic.Errors);
        Assert.Contains("target", overlayDiagnostic.Errors[0].Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(jsonNode["servers"]?[0]?["description"]);
    }

    [Fact]
    public void ApplyToDocument_ShouldAddErrorForUnsupportedActionType()
    {
        // Arrange
        var overlayDocument = new OverlayDocument
        {
            Actions = [new UnsupportedAction()]
        };
        var jsonNode = new JsonObject { ["info"] = new JsonObject { ["title"] = "Test" } };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.False(result, "ApplyToDocument should return false for an unsupported action type.");
        Assert.Single(overlayDiagnostic.Errors);
        Assert.Equal("/actions/0", overlayDiagnostic.Errors[0].Pointer);
        Assert.Contains(nameof(OverlayAction), overlayDiagnostic.Errors[0].Message, StringComparison.Ordinal);
        Assert.Contains(nameof(OverlayReusableActionReference), overlayDiagnostic.Errors[0].Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("my/action", "my~1action")]
    [InlineData("my~action", "my~0action")]
    [InlineData("my/~action", "my~1~0action")]
    public void ApplyToDocument_WithReusableActionReferenceContainingSpecialCharacters_ShouldResolveAndApplyAction(
        string actionKey,
        string encodedKey)
    {
        // Arrange
        var overlayDocument = new OverlayDocument();
        overlayDocument.Components = new OverlayComponents
        {
            Actions = new Dictionary<string, OverlayReusableAction>(StringComparer.Ordinal)
            {
                [actionKey] = new OverlayReusableAction
                {
                    Fields = new OverlayAction
                    {
                        Update = new JsonObject
                        {
                            ["description"] = "Added by reusable action"
                        }
                    }
                }
            }
        };
        overlayDocument.Actions =
        [
            new OverlayReusableActionReference(actionKey, overlayDocument)
            {
                Reference = new OverlayReusableActionReferenceItem(actionKey, overlayDocument)
                {
                    Target = "$.info"
                }
            }
        ];

        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject { ["title"] = "Test" }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.True(result, $"ApplyToDocument should succeed for action key '{actionKey}'.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Equal("Added by reusable action", jsonNode["info"]?["description"]?.ToString());

        // Verify the serialized reference uses the correctly encoded form
        var referenceItem = ((OverlayReusableActionReference)overlayDocument.Actions[0]).Reference;
        Assert.Equal($"#/components/actions/{encodedKey}", referenceItem.Reference);
    }

    [Theory]
    [InlineData("my/action", "#/components/actions/my~1action")]
    [InlineData("my~action", "#/components/actions/my~0action")]
    [InlineData("my/~action", "#/components/actions/my~1~0action")]
    public async Task ApplyToDocument_WithDeserializedReusableActionReferenceContainingSpecialCharacters_ShouldResolveAndApplyAction(
        string actionKey,
        string encodedReference)
    {
        // Arrange – build an in-memory overlay YAML that uses the encoded reference
        var overlayYaml = $"""
            overlay: '1.0.0'
            info:
              title: Test
              version: '1.0.0'
            x-components:
              actions:
                '{actionKey}':
                  fields:
                    update:
                      description: Added by reusable action
            actions:
              - 'x-$ref': '{encodedReference}'
                target: '$.info'
            """;

        var readResult = await OverlayModelFactory.ParseAsync(overlayYaml, "yaml", cancellationToken: TestContext.Current.CancellationToken);
        var overlayDocument = readResult.Document;
        var diags = readResult.Diagnostic;

        Assert.NotNull(overlayDocument);
        Assert.NotNull(diags);
        Assert.Empty(diags.Errors);

        var jsonNode = new JsonObject
        {
            ["info"] = new JsonObject { ["title"] = "Test" }
        };
        var overlayDiagnostic = new OverlayDiagnostic();

        // Act
        var result = overlayDocument.ApplyToDocument(jsonNode, overlayDiagnostic);

        // Assert
        Assert.True(result, $"ApplyToDocument should succeed for encoded reference '{encodedReference}'.");
        Assert.Empty(overlayDiagnostic.Errors);
        Assert.Equal("Added by reusable action", jsonNode["info"]?["description"]?.ToString());
    }

    private static OverlayDocument CreateOverlayDocument(Uri? extends = null, Uri? self = null)
    {
        return new OverlayDocument
        {
            Extends = extends,
            Self = self,
            Actions =
            [
                new OverlayAction
                {
                    Target = "$.info",
                    Update = new JsonObject
                    {
                        ["description"] = "Updated description"
                    }
                }
            ]
        };
    }

    private static JsonObject CreateTargetDocument(string? self)
    {
        var document = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["title"] = "Test title",
                ["version"] = "1.0.0"
            }
        };

        if (self is not null)
        {
            document["$self"] = self;
        }

        return document;
    }

    private static MemoryStream CreateOverlayStream(string extends)
    {
        return new MemoryStream(System.Text.Encoding.UTF8.GetBytes(CreateOverlayJson(extends)));
    }

    private static string CreateOverlayJson(string extends)
    {
        return $$"""
            {
              "overlay": "1.2.0",
              "extends": "{{extends}}",
              "actions": [
                {
                  "target": "$.info",
                  "update": {
                    "description": "Updated description"
                  }
                }
              ]
            }
            """;
    }

    private const string TargetDocumentWithExternalSchemaReference = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Test API", "version": "1.0.0" },
          "paths": {},
          "components": {
            "schemas": {
              "Pet": { "$ref": "schemas/common.json#/components/schemas/Pet" }
            }
          }
        }
        """;

    private static void AssertExternalSchemaReferenceResolves(OpenApiDocument document, Uri targetUri)
    {
        Assert.Equal(targetUri, document.BaseUri);
        Assert.NotNull(document.Components);
        Assert.NotNull(document.Components.Schemas);
        var reference = Assert.IsType<OpenApiSchemaReference>(document.Components.Schemas["Pet"]);
        var externalNode = JsonNode.Parse("""
            {
              "openapi": "3.1.0",
              "info": { "title": "Shared schemas", "version": "1.0.0" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": { "type": "object", "description": "Resolved external schema" }
                }
              }
            }
            """);
        Assert.NotNull(externalNode);
        var (externalDocument, diagnostic) = new OpenApiJsonReader().Read(
            externalNode, new Uri(targetUri, "schemas/common.json"), new OpenApiReaderSettings());
        Assert.NotNull(externalDocument);
        Assert.NotNull(diagnostic);
        Assert.Empty(diagnostic.Errors);
        Assert.NotNull(externalDocument.Components);
        Assert.NotNull(externalDocument.Components.Schemas);
        var schema = externalDocument.Components.Schemas["Pet"];
        Assert.NotNull(document.Workspace);
        document.Workspace.RegisterComponents(externalDocument);
        var externalResource = reference.Reference.ExternalResource;
        Assert.NotNull(externalResource);
        document.Workspace.AddDocumentId(externalResource, new Uri(document.BaseUri, externalResource));

        Assert.Same(schema, reference.Target);
    }

    private static HttpResponseMessage CreateTargetResponse()
    {
        const string targetDocument =
            """
            {
              "openapi": "3.1.0",
              "info": {
                "title": "Test API",
                "version": "1.0.0"
              },
              "paths": {}
            }
            """;

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(targetDocument, System.Text.Encoding.UTF8, "application/json")
        };
    }

    private sealed class TestHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        public List<Uri> RequestUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.NotNull(request.RequestUri);
            RequestUris.Add(request.RequestUri);
            return Task.FromResult(responseFactory(request));
        }
    }

    private sealed class UnsupportedAction : IOverlayAction
    {
        public string? Target => null;
        public string? Description => null;
        public bool? Remove => null;
        public JsonNode? Update => null;
        public string? Copy => null;
        public IDictionary<string, IOverlayExtension>? Extensions { get; set; }
        public void SerializeAsV1(Microsoft.OpenApi.IOpenApiWriter writer) { }
        public void SerializeAsV1_1(Microsoft.OpenApi.IOpenApiWriter writer) { }
        public void SerializeAsV1_2(Microsoft.OpenApi.IOpenApiWriter writer) { }
    }

    public void Dispose()
    {
        // Cleanup
        if (File.Exists(_tempFilePath))
        {
            File.Delete(_tempFilePath);
        }
    }
}