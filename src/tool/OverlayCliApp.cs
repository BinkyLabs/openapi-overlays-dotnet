using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using BinkyLabs.OpenApi.Overlays.Reader;

using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;
using Microsoft.OpenApi.YamlReader;

using SharpYaml;
using SharpYaml.Serialization;

namespace BinkyLabs.OpenApi.Overlays.Cli;

internal static class OverlayCliApp
{
    public static async Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        var rootCommand = new RootCommand("BinkyLabs OpenAPI Overlays CLI - Apply overlays to OpenAPI documents");
        var applyCommand = CreateApplyCommand("apply", "Apply one or more overlays to an OpenAPI document", ApplyOverlaysAsync);
        rootCommand.Add(applyCommand);
        var applyAndNormalizeCommand = CreateApplyCommand("apply-and-normalize", "Apply one or more overlays to an OpenAPI document, and normalize the output with OpenAPI.net", ApplyOverlaysAndNormalizeAsync);
        rootCommand.Add(applyAndNormalizeCommand);
        var validateCommand = CreateValidateCommand();
        rootCommand.Add(validateCommand);
        return await rootCommand.Parse(args).InvokeAsync(cancellationToken: cancellationToken);
    }

    private static Argument<string> CreateInputArgument()
    {
        var inputArgument = new Argument<string>("input") { Description = "Path to the input OpenAPI document" };
        return inputArgument;
    }

    private static Option<string[]> CreateOverlayOption()
    {
        var overlayOption = new Option<string[]>("--overlay") { Description = "Path to overlay file(s). Can be specified multiple times." };
        overlayOption.Aliases.Add("-o");
        overlayOption.Arity = ArgumentArity.OneOrMore;
        overlayOption.Required = true;
        return overlayOption;
    }

    private static Option<string> CreateOutputOption()
    {
        var outputOption = new Option<string>("--output") { Description = "Path for the output file" };
        outputOption.Aliases.Add("-out");
        outputOption.Required = true;
        return outputOption;
    }

    private static Option<bool> CreateForceOption()
    {
        var forceOption = new Option<bool>("--force") { Description = "Overwrite output file without confirmation" };
        forceOption.Aliases.Add("-f");
        return forceOption;
    }

    private static Option<bool> CreateStrictOption()
    {
        var strictOption = new Option<bool>("--strict") { Description = "Treat targets that match zero nodes as errors instead of warnings" };
        strictOption.Aliases.Add("-s");
        return strictOption;
    }

    private static Option<bool> CreateWarningsAsErrorsOption()
    {
        var warningsAsErrorsOption = new Option<bool>("--warnings-as-errors") { Description = "Treat warnings as errors" };
        return warningsAsErrorsOption;
    }

    private static Command CreateValidateCommand()
    {
        var validateCommand = new Command("validate", "Validate an Overlay document and report errors and warnings");
        var overlayArgument = new Argument<string>("overlay") { Description = "Path or URL to the Overlay document" };
        var warningsAsErrorsOption = CreateWarningsAsErrorsOption();

        validateCommand.Add(overlayArgument);
        validateCommand.Add(warningsAsErrorsOption);

        validateCommand.SetAction(async (parseResult, cancellationToken) =>
        {
            var overlay = parseResult.GetValue(overlayArgument);
            var warningsAsErrors = parseResult.GetValue(warningsAsErrorsOption);

            if (string.IsNullOrEmpty(overlay))
            {
                await Console.Error.WriteLineAsync("Error: Overlay argument is required.");
                return 1;
            }

            return await ValidateOverlayAsync(overlay, warningsAsErrors, cancellationToken).ConfigureAwait(false);
        });

        return validateCommand;
    }

    private static Command CreateApplyCommand(string name, string description, Func<string, string[], string, bool, CancellationToken, Task> applyAsync)
    {
        var applyCommand = new Command(name, description);

        var inputArgument = CreateInputArgument();

        var overlayOption = CreateOverlayOption();

        var outputOption = CreateOutputOption();

        var forceOption = CreateForceOption();

        var strictOption = CreateStrictOption();

        applyCommand.Add(inputArgument);
        applyCommand.Add(overlayOption);
        applyCommand.Add(outputOption);
        applyCommand.Add(forceOption);
        applyCommand.Add(strictOption);

        applyCommand.SetAction(async (parseResult, cancellationToken) =>
        {
            var input = parseResult.GetValue(inputArgument);
            var overlays = parseResult.GetValue(overlayOption);
            var output = parseResult.GetValue(outputOption);
            var force = parseResult.GetValue(forceOption);
            var strict = parseResult.GetValue(strictOption);

            if (string.IsNullOrEmpty(input))
            {
                await Console.Error.WriteLineAsync("Error: Input argument is required.");
                return 1;
            }

            if (string.IsNullOrEmpty(output))
            {
                await Console.Error.WriteLineAsync("Error: Output option is required.");
                return 1;
            }

            return await HandleCommandAsync(input, overlays ?? [], output, force, strict, applyAsync, cancellationToken);
        });

        return applyCommand;
    }

    private static async Task<int> ValidateOverlayAsync(string overlay, bool warningsAsErrors, CancellationToken cancellationToken)
    {
        try
        {
            await Console.Out.WriteLineAsync($"Validating overlay: {overlay}");

            if (!IsHttpUrl(overlay) && !File.Exists(overlay))
            {
                await Console.Error.WriteLineAsync($"Error: Overlay file '{overlay}' does not exist.");
                return 1;
            }

            var (_, diagnostic) = await OverlayDocument.LoadFromUrlAsync(overlay, token: cancellationToken).ConfigureAwait(false);
            diagnostic ??= new OverlayDiagnostic();

            DisplayDiagnostics("Errors", diagnostic.Errors, Console.Error);
            DisplayDiagnostics("Warnings", diagnostic.Warnings, warningsAsErrors ? Console.Error : Console.Out);

            if (diagnostic.Errors.Count > 0)
            {
                return 1;
            }

            if (warningsAsErrors && diagnostic.Warnings.Count > 0)
            {
                await Console.Error.WriteLineAsync("Warnings were treated as errors.");
                return 1;
            }

            await Console.Out.WriteLineAsync("Overlay document is valid.");
            return 0;
        }
        catch (OperationCanceledException)
        {
            await Console.Out.WriteLineAsync("Operation was cancelled.");
            return 130;
        }
        catch (UnauthorizedAccessException ex)
        {
            await Console.Error.WriteLineAsync($"Error: {ex.Message}");
            return 1;
        }
        catch (IOException ex)
        {
            await Console.Error.WriteLineAsync($"Error: {ex.Message}");
            return 1;
        }
        catch (OpenApiReaderException ex)
        {
            await Console.Error.WriteLineAsync($"Error: {ex.Message}");
            return 1;
        }
        catch (JsonException ex)
        {
            await Console.Error.WriteLineAsync($"Error: {ex.Message}");
            return 1;
        }
        catch (YamlException ex)
        {
            await Console.Error.WriteLineAsync($"Error: {ex.Message}");
            return 1;
        }
    }

    private static bool IsHttpUrl(string value) =>
        value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    private static void DisplayDiagnostics(string title, IList<OpenApiError> diagnostics, TextWriter writer)
    {
        if (diagnostics.Count == 0)
        {
            return;
        }

        writer.WriteLine($"{title}:");
        foreach (var diagnostic in diagnostics)
        {
            writer.WriteLine($"  - {FormatDiagnostic(diagnostic)}");
        }
    }

    private static string FormatDiagnostic(OpenApiError diagnostic)
    {
        return string.IsNullOrEmpty(diagnostic.Pointer) ?
            diagnostic.Message :
            $"{diagnostic.Pointer}: {diagnostic.Message}";
    }

    private static async Task<int> HandleCommandAsync(
        string input,
        string[] overlays,
        string output,
        bool force,
        bool strict,
        Func<string, string[], string, bool, CancellationToken, Task> applyAsync,
        CancellationToken cancellationToken)
    {
        try
        {
            await Console.Out.WriteLineAsync($"Applying overlays to OpenAPI document...");
            await Console.Out.WriteLineAsync($"Input: {input}");
            await Console.Out.WriteLineAsync($"Overlays: {string.Join(", ", overlays)}");
            await Console.Out.WriteLineAsync($"Output: {output}");

            if (!File.Exists(input))
            {
                await Console.Error.WriteLineAsync($"Error: Input file '{input}' does not exist.");
                return 1;
            }

            var missingOverlays = overlays.Where(overlay => !File.Exists(overlay)).ToArray();
            if (missingOverlays.Length > 0)
            {
                foreach (var overlay in missingOverlays)
                {
                    await Console.Error.WriteLineAsync($"Error: Overlay file '{overlay}' does not exist.");
                }
                return 1;
            }

            var outputDirectory = Path.GetDirectoryName(output);
            if (!string.IsNullOrEmpty(outputDirectory) && !Directory.Exists(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }
            else if (File.Exists(output) && !force)
            {
                // Check if output file exists and ask for confirmation if not forced
                await Console.Out.WriteAsync($"Output file '{output}' already exists. Overwrite? (y/n): ");
                var response = Console.ReadLine();
                if (!"y".Equals(response?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    await Console.Out.WriteLineAsync("Operation cancelled by user.");
                    return 0;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();

            await applyAsync(input, overlays, output, strict, cancellationToken).ConfigureAwait(false);

            Console.WriteLine("Overlays applied successfully!");
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("Operation was cancelled.");
            return 130;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"Error: {ex.Message}");
            return 1;
        }
    }

    private static async Task<(OverlayDocument CombinedOverlay, List<OverlayDiagnostic> AllDiagnostics)> LoadAndCombineOverlaysAsync(
        string[] overlayPaths,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine("Processing input document...");

        var allDiagnostics = new List<OverlayDiagnostic>();
        var overlayDocuments = new List<OverlayDocument>();

        foreach (var overlayPath in overlayPaths)
        {
            Console.WriteLine($"Loading overlay: {Path.GetFileName(overlayPath)}...");
            cancellationToken.ThrowIfCancellationRequested();

            using var overlayStream = new FileStream(overlayPath, FileMode.Open, FileAccess.Read);

            var (overlayDocument, overlayDiagnostic) = await OverlayDocument.LoadFromStreamAsync(overlayStream, cancellationToken: cancellationToken);

            if (overlayDocument == null)
            {
                throw new InvalidOperationException($"Failed to load overlay: {overlayPath}. Errors: {string.Join(", ", overlayDiagnostic?.Errors.Select(e => e.Message) ?? Array.Empty<string>())}");
            }

            overlayDocuments.Add(overlayDocument);

            if (overlayDiagnostic != null)
            {
                allDiagnostics.Add(overlayDiagnostic);
            }
        }

        var combinedOverlay = overlayDocuments.Count switch
        {
            0 => throw new InvalidOperationException("No overlays to apply."),
            1 => overlayDocuments[0],
            _ => overlayDocuments[0].CombineWith([.. overlayDocuments[1..]]),
        };

        return (combinedOverlay, allDiagnostics);
    }

    private static void DisplayWarnings(List<OverlayDiagnostic> allDiagnostics)
    {
        var allWarnings = allDiagnostics.SelectMany(static d => d.Warnings).ToArray();
        if (allWarnings.Length > 0)
        {
            Console.WriteLine($"{allWarnings.Length} Warnings during processing:");
            foreach (var warning in allWarnings)
            {
                Console.WriteLine($"  - {warning.Message}");
            }
        }
    }

    private static void CheckDiagnosticsAndThrowIfErrors(
        OpenApiDiagnostic? openApiDocumentDiagnostic,
        OverlayDiagnostic applyOverlayDiagnostic)
    {
        if (openApiDocumentDiagnostic is { Errors.Count: > 0 })
        {
            var errorMessages = string.Join(", ", openApiDocumentDiagnostic.Errors.Select(static e => e.Message));
            throw new InvalidOperationException($"Failed to apply overlays. Errors: {errorMessages}");
        }
        else if (applyOverlayDiagnostic is { Errors.Count: > 0 })
        {
            var errorMessages = string.Join(", ", applyOverlayDiagnostic.Errors.Select(static e => e.Message));
            throw new InvalidOperationException($"Failed to apply overlays. Errors: {errorMessages}");
        }
    }

    private static async Task ApplyOverlaysAndNormalizeAsync(
        string inputPath,
        string[] overlayPaths,
        string outputPath,
        bool strict,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var (combinedOverlay, allDiagnostics) = await LoadAndCombineOverlaysAsync(overlayPaths, cancellationToken);

            var (openApiDocument, applyOverlayDiagnostic, openApiDocumentDiagnostic, _) = await combinedOverlay.ApplyToDocumentAndLoadAsync(inputPath, strict: strict, cancellationToken: cancellationToken);
            allDiagnostics.Add(applyOverlayDiagnostic);

            if (openApiDocument is null || applyOverlayDiagnostic is { Errors.Count: > 0 })
            {
                CheckDiagnosticsAndThrowIfErrors(openApiDocumentDiagnostic, applyOverlayDiagnostic);
                throw new InvalidOperationException("OpenApiDocument is null after applying overlays.");
            }

            Console.WriteLine("Writing output document...");

            using var outputStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write);

            await openApiDocument.SerializeAsync(outputStream, openApiDocumentDiagnostic?.SpecificationVersion ?? OpenApiSpecVersion.OpenApi3_1, openApiDocumentDiagnostic?.Format ?? OpenApiConstants.Json, cancellationToken);

            DisplayWarnings(allDiagnostics);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException($"Failed to apply overlays: {ex.Message}", ex);
        }
    }

    private static async Task ApplyOverlaysAsync(
        string inputPath,
        string[] overlayPaths,
        string outputPath,
        bool strict,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var (combinedOverlay, allDiagnostics) = await LoadAndCombineOverlaysAsync(overlayPaths, cancellationToken);

            var (jsonNode, applyOverlayDiagnostic, openApiDocumentDiagnostic, _) = await combinedOverlay.ApplyToDocumentAsync(inputPath, strict: strict, cancellationToken: cancellationToken);
            allDiagnostics.Add(applyOverlayDiagnostic);

            if (jsonNode is null || applyOverlayDiagnostic is { Errors.Count: > 0 })
            {
                CheckDiagnosticsAndThrowIfErrors(openApiDocumentDiagnostic, applyOverlayDiagnostic);
                throw new InvalidOperationException("JsonNode is null after applying overlays.");
            }

            Console.WriteLine("Writing output document...");

            using var outputStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write);

            switch (openApiDocumentDiagnostic?.Format)
            {
                case "yml":
                case "yaml":
                    var yamlStream = new YamlStream(new YamlDocument(jsonNode.ToYamlNode()));
                    var writer = new StreamWriter(outputStream);
                    yamlStream.Save(writer, true);
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case "json":
                    await using (var jsonWriter = new Utf8JsonWriter(outputStream))
                    {
                        jsonNode.WriteTo(jsonWriter);
                    }
                    break;
                default:
                    throw new NotImplementedException($"'{openApiDocumentDiagnostic?.Format}' output format is not yet implemented.");
            }

            await outputStream.FlushAsync(cancellationToken).ConfigureAwait(false);

            DisplayWarnings(allDiagnostics);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException($"Failed to apply overlays: {ex.Message}", ex);
        }
    }
}