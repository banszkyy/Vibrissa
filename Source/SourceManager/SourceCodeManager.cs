using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using Vibrissa.Logging;
using Vibrissa.Parsing;
using Vibrissa.Parsing.AST;
using Vibrissa.Preprocessing;
using Vibrissa.Tokens;

namespace Vibrissa.Source;

public struct SourceManagerSettings
{
    public ImmutableHashSet<string> PreprocessorVariables { get; set; }
    public ImmutableArray<string> AdditionalImports { get; set; }
    public ImmutableArray<ISourceProvider> SourceProviders { get; set; }
    public TokenizerSettings? TokenizerSettings { get; set; }
    public IDictionary<Uri, CacheItem>? Cache { get; set; }
    public bool SourcePartiallyAvaliable { get; set; }

    public SourceManagerSettings(SourceManagerSettings other)
    {
        PreprocessorVariables = other.PreprocessorVariables;
        AdditionalImports = other.AdditionalImports;
        SourceProviders = other.SourceProviders;
        TokenizerSettings = other.TokenizerSettings;
        Cache = other.Cache;
        SourcePartiallyAvaliable = other.SourcePartiallyAvaliable;
    }
}

public class ImportIndex
{
    public readonly List<ImportIndex> Children = new();

    public void ToList(List<ImportIndex> list)
    {
        list.Add(this);
        foreach (ImportIndex child in Children) child.ToList(list);
    }

    public ImportIndex Next()
    {
        ImportIndex importIndex = new();
        Children.Add(importIndex);
        return importIndex;
    }
}

public readonly record struct ParsedFile(
    Uri File,
    UsingDirective? Using,
    TokenizerResult Tokens,
    ParserResult AST,
    ImportIndex Index,
    string Text
);

record PendingFile(
    Uri Uri,
    UsingDirective? Initiator,
#if UNITY
    UnityEngine.Awaitable<Stream> Task,
#else
    Task<Stream> Task,
#endif
    ImportIndex Index,
    ulong Version
);

public class SourceCodeManager
{
    readonly HashSet<Uri> CompiledUris;
    readonly DiagnosticsCollection Diagnostics;
    readonly SourceManagerSettings Settings;
    readonly List<PendingFile> PendingFiles;
    readonly List<ParsedFile> ParsedFiles;
    readonly HashSet<Uri> CacheHits;
    readonly ITraceLogger? Logger;

    public SourceCodeManager(DiagnosticsCollection diagnostics, SourceManagerSettings settings, ITraceLogger? logger)
    {
        settings.TokenizerSettings ??= TokenizerSettings.Default;
        settings.Cache ??= new ConcurrentDictionary<Uri, CacheItem>();

        Settings = settings;
        CompiledUris = new();
        Diagnostics = diagnostics;
        PendingFiles = new();
        ParsedFiles = new();
        CacheHits = new();
        Logger = logger;
    }

    void ProcessPendingFiles()
    {
        for (int i = 0; i < PendingFiles.Count; i++)
        {
#pragma warning disable IDE0008 // Use explicit type
            var awaiter = PendingFiles[i].Task.GetAwaiter();
#pragma warning restore IDE0008
            if (!awaiter.IsCompleted) break;
            PendingFile finishedFile = PendingFiles[i];
            PendingFiles.RemoveAt(i--);

            Stream? content;

            try
            {
                content = awaiter.GetResult();
            }
            catch (FileNotFoundException)
            {
                content = null;
            }
            catch (Exception ex)
            {
                if (finishedFile.Initiator is null)
                { Diagnostics.Add(Diagnostic.Error(ex.Message)); }
                else
                { Diagnostics.Add(DiagnosticAt.Error(ex.Message, finishedFile.Initiator)); }
                break;
            }

            if (content is null)
            {
                if (finishedFile.Initiator is null)
                { Diagnostics.Add(Diagnostic.Error($"File \"{finishedFile.Uri}\" not found").WithSuberrors(Diagnostic.Error($"{nameof(FileNotFoundException)} exception"))); }
                else
                { Diagnostics.Add(DiagnosticAt.Error($"File \"{finishedFile.Uri}\" not found", finishedFile.Initiator).WithSuberrors(Diagnostic.Error($"{nameof(FileNotFoundException)} exception"))); }
                break;
            }

            string text = new StreamReader(content).ReadToEnd();
            content.Dispose();

            PreprocessorResult preprocessed = Preprocessor.Process(text, Settings.PreprocessorVariables, Diagnostics, finishedFile.Uri);

            TokenizerResult tokens = Tokenizer.Tokenize(
                preprocessed,
                Diagnostics,
                finishedFile.Uri,
                Settings.TokenizerSettings
            );

            ParserResult ast = Parser.Parse(tokens.Tokens, finishedFile.Uri, Diagnostics);

            //if (ast.Usings.Any())
            //{ Logger?.LogDebug("Loading files ..."); }

            ParsedFiles.Add(new ParsedFile(finishedFile.Uri, finishedFile.Initiator, tokens, ast, finishedFile.Index, text));
            if (Settings.Cache is not null)
            {
                Settings.Cache[finishedFile.Uri] = new CacheItem(
                    finishedFile.Version,
                    text,
                    tokens,
                    ast
                );
            }

            foreach (UsingDirective @using in ast.Usings)
            {
                LoadSource(@using, finishedFile.Index, @using.PathString, finishedFile.Uri, out _);
            }
        }
    }

    bool LoadSource(UsingDirective? initiator, ImportIndex initiatorIndex, string requestedFile, Uri? currentFile, [NotNullWhen(true)] out Uri? resolvedUri)
    {
        resolvedUri = null;
        bool wasHandlerFound = false;
        List<ISourceProviderResult> sourceProviderResults = new();

        foreach (ISourceProvider sourceProvider in Settings.SourceProviders)
        {
            ulong version = 0;

            if (sourceProvider is ISourceQueryProvider queryProvider)
            {
                foreach (Uri query in queryProvider.GetQuery(requestedFile, currentFile))
                {
                    if (CompiledUris.Contains(query))
                    {
                        resolvedUri = query;
                        if (initiator is not null) initiator.CompiledUri = resolvedUri;
                        return true;
                    }
                }

                if (sourceProvider is IVersionProvider versionProvider)
                {
                    foreach (Uri query in queryProvider.GetQuery(requestedFile, currentFile))
                    {
                        if (versionProvider.TryGetVersion(query, out version) && version != 0)
                        {
                            if (Settings.Cache!.TryGetValue(query, out CacheItem? cache) && cache.Version == version)
                            {
                                resolvedUri = query;
                                if (initiator is not null) initiator.CompiledUri = resolvedUri;

                                if (!CompiledUris.Add(query)) return true;

                                //Logger?.LogDebug($"Cache hit {query}");

                                ImportIndex index = initiatorIndex.Next();

                                ParsedFiles.Add(new ParsedFile(query, initiator, cache.TokenizerResult, cache.ParserResult, index, cache.Content));
                                CacheHits.Add(query);

                                //if (cache.ParserResult.Usings.Any())
                                //{ Logger?.LogDebug("Loading files ..."); }

                                foreach (UsingDirective @using in cache.ParserResult.Usings)
                                {
                                    LoadSource(@using, index, @using.PathString, query, out _);
                                }

                                return true;
                            }
                            break;
                        }
                    }
                }
            }

            if (sourceProvider is ISourceProviderSync providerSync)
            {
                SourceProviderResultSync res = providerSync.TryLoad(requestedFile, currentFile);
                sourceProviderResults.Add(res);
                switch (res.Type)
                {
                    case SourceProviderResultType.Success:
                        resolvedUri = res.ResolvedUri!;
                        wasHandlerFound = true;
                        if (initiator is not null) initiator.CompiledUri = resolvedUri;
                        if (CompiledUris.Contains(resolvedUri))
                        { return true; }
                        CompiledUris.Add(resolvedUri);

                        if (res.Stream is null)
                        {
                            if (initiator is null)
                            { Diagnostics.Add(Diagnostic.Internal($"Invalid handler for \"{resolvedUri}\": resulted in success but not provided a data stream")); }
                            else
                            { Diagnostics.Add(DiagnosticAt.Internal($"Invalid handler for \"{resolvedUri}\": resulted in success but not provided a data stream", initiator.Position, initiator.File)); }
                            return false;
                        }
#if UNITY
                        UnityEngine.AwaitableCompletionSource<Stream> task = new();
                        task.SetResult(res.Stream);
                        PendingFiles.Add(new PendingFile(resolvedUri, initiator, task.Awaitable, initiatorIndex.Next(), version));
#else
                        PendingFiles.Add(new PendingFile(resolvedUri, initiator, Task.FromResult(res.Stream), initiatorIndex.Next(), version));
#endif
                        return true;
                    case SourceProviderResultType.NotFound:
                        resolvedUri = res.ResolvedUri!;
                        wasHandlerFound = true;
                        continue;
                    case SourceProviderResultType.Error:
                        resolvedUri = res.ResolvedUri!;
                        wasHandlerFound = true;
                        if (initiator is null)
                        { Diagnostics.Add(Diagnostic.Error(res.ErrorMessage ?? $"Failed to load \"{resolvedUri?.ToString() ?? requestedFile}\"")); }
                        else
                        { Diagnostics.Add(DiagnosticAt.Error(res.ErrorMessage ?? $"Failed to load \"{resolvedUri?.ToString() ?? requestedFile}\"", initiator.Position, initiator.File)); }
                        return false;
                    case SourceProviderResultType.NextHandler:
                        continue;
                }
            }
            else if (sourceProvider is ISourceProviderAsync providerAsync)
            {
                SourceProviderResultAsync res = providerAsync.TryLoad(requestedFile, currentFile);
                sourceProviderResults.Add(res);
                switch (res.Type)
                {
                    case SourceProviderResultType.Success:
                        resolvedUri = res.ResolvedUri!;
                        wasHandlerFound = true;
                        if (initiator is not null) initiator.CompiledUri = resolvedUri;
                        if (CompiledUris.Contains(resolvedUri))
                        { return true; }
                        CompiledUris.Add(resolvedUri);

                        if (res.Stream is null)
                        {
                            if (initiator is null)
                            {
                                Diagnostics.Add(Diagnostic.Internal($"Invalid handler for \"{resolvedUri}\": resulted in success but not provided a data stream"));
                            }
                            else
                            {
                                Diagnostics.Add(DiagnosticAt.Internal($"Invalid handler for \"{resolvedUri}\": resulted in success but not provided a data stream", initiator.Position, initiator.File));
                            }
                            return false;
                        }
                        PendingFiles.Add(new PendingFile(resolvedUri, initiator, res.Stream, initiatorIndex.Next(), version));
                        return true;
                    case SourceProviderResultType.NotFound:
                        resolvedUri = res.ResolvedUri!;
                        wasHandlerFound = true;
                        continue;
                    case SourceProviderResultType.Error:
                        resolvedUri = res.ResolvedUri!;
                        wasHandlerFound = true;
                        if (initiator is null)
                        { Diagnostics.Add(Diagnostic.Error(res.ErrorMessage ?? $"Failed to load \"{resolvedUri?.ToString() ?? requestedFile}\"")); }
                        else
                        { Diagnostics.Add(DiagnosticAt.Error(res.ErrorMessage ?? $"Failed to load \"{resolvedUri?.ToString() ?? requestedFile}\"", initiator.Position, initiator.File)); }
                        return false;
                    case SourceProviderResultType.NextHandler:
                        continue;
                }
            }
            else
            {
                throw new NotImplementedException();
            }
        }

        if (initiator is not null)
        {
            if (wasHandlerFound)
            {
                Diagnostics.Add(DiagnosticAt.Error($"File \"{requestedFile}\" not found", initiator, ignoreOnPartialSource: true)
                    .WithSuberrors(sourceProviderResults.Select(v => Diagnostic.Error($"{v.Type} {v.ResolvedUri} - {v.ErrorMessage}"))));
            }
            else
            {
                Diagnostics.Add(DiagnosticAt.Error($"No handler exists for \"{requestedFile}\"", initiator, ignoreOnPartialSource: true));
            }
        }
        else
        {
            if (wasHandlerFound)
            {
                Diagnostics.Add(Diagnostic.Error($"File \"{requestedFile}\" not found", ignoreOnPartialSource: true)
                    .WithSuberrors(sourceProviderResults.Select(v => Diagnostic.Error($"{v.Type} {v.ResolvedUri} - {v.ErrorMessage}"))));
            }
            else
            {
                Diagnostics.Add(Diagnostic.Error($"No handler exists for \"{requestedFile}\"", ignoreOnPartialSource: true));
            }
        }
        return false;
    }

#if UNITY
    public static UnityEngine.Awaitable<Stream>? LoadSourceAsync(IEnumerable<ISourceProvider>? sourceProviders, string requestedFile, Uri? currentFile = null)
#else
    public static Task<Stream>? LoadSourceAsync(IEnumerable<ISourceProvider>? sourceProviders, string requestedFile, Uri? currentFile = null)
#endif
    {
        if (sourceProviders is null) return null;
        foreach (ISourceProvider sourceProvider in sourceProviders)
        {
            if (sourceProvider is ISourceProviderSync providerSync)
            {
                SourceProviderResultSync res = providerSync.TryLoad(requestedFile, currentFile);
                switch (res.Type)
                {
                    case SourceProviderResultType.Success:
                        if (res.Stream is null) return null;
#if UNITY
                        UnityEngine.AwaitableCompletionSource<Stream> task = new();
                        task.SetResult(res.Stream);
                        return task.Awaitable;
#else
                        return Task.FromResult(res.Stream);
#endif
                    case SourceProviderResultType.NotFound:
                        continue;
                    case SourceProviderResultType.Error:
                        return null;
                    case SourceProviderResultType.NextHandler:
                        continue;
                }
            }
            else if (sourceProvider is ISourceProviderAsync providerAsync)
            {
                SourceProviderResultAsync res = providerAsync.TryLoad(requestedFile, currentFile);
                switch (res.Type)
                {
                    case SourceProviderResultType.Success:
                        return res.Stream;
                    case SourceProviderResultType.NotFound:
                        continue;
                    case SourceProviderResultType.Error:
                        return null;
                    case SourceProviderResultType.NextHandler:
                        continue;
                }
            }
            else
            {
                throw new NotImplementedException();
            }
        }

        return null;
    }

    public static string? LoadSource(IEnumerable<ISourceProvider>? sourceProviders, string requestedFile, Uri? currentFile = null)
    {
        try
        {
            if (sourceProviders is null) return null;
#if UNITY
            UnityEngine.Awaitable<Stream>? res = LoadSourceAsync(sourceProviders, requestedFile, currentFile);
            if (res is null) return null;

            UnityEngine.Awaitable<Stream>.Awaiter awaiter = res.GetAwaiter();
            if (!awaiter.IsCompleted)
            {
                UnityEngine.Debug.LogWarning($"Async source providers are not supported in Unity. There is currently an async operation running in the background, and I can't do much about it.");
                return null;
            }

            using StreamReader reader = new(awaiter.GetResult());
            return reader.ReadToEnd();
#else
            Task<Stream>? res = LoadSourceAsync(sourceProviders, requestedFile, currentFile);
            if (res is null) return null;

            res.Wait();
            if (res.Result is null) return null;

            using StreamReader reader = new(res.Result);
            return reader.ReadToEnd();
#endif
        }
        catch (Exception)
        {
            return null;
        }
    }

#if UNITY
    static readonly Unity.Profiling.ProfilerMarker _marker = new("Vibrissa.SourceCodeManager.Collect");
    static readonly Unity.Profiling.ProfilerMarker _markerWait = new("Vibrissa.SourceCodeManager.WaitForFiles");
#endif

    SourceCodeManagerResult Entry(ReadOnlySpan<string> files, ImmutableArray<string> additionalImports)
    {
#if UNITY
        using Unity.Profiling.ProfilerMarker.AutoScope _1 = _marker.Auto();
#endif

        Uri? resolvedEntry = null;

        ImportIndex rootIndex = new();

        foreach (string file in files)
        {
            if (!LoadSource(null, rootIndex, file, null, out resolvedEntry))
            {
                if (resolvedEntry is null)
                { Uri.TryCreate(file, UriKind.RelativeOrAbsolute, out resolvedEntry); }

                return new()
                {
                    ParsedFiles = ImmutableArray<ParsedFile>.Empty,
                    ResolvedEntry = resolvedEntry,
                    CacheHits = CacheHits.ToImmutableHashSet(),
                };
            }
        }

        if (!additionalImports.IsDefault)
        {
            foreach (string additionalImport in additionalImports)
            {
                LoadSource(null, rootIndex, additionalImport, null, out _);
            }
        }

#if UNITY
        using Unity.Profiling.ProfilerMarker.AutoScope _2 = _markerWait.Auto();
#endif
        while (PendingFiles.Count > 0)
        {
#if UNITY
#else
            PendingFiles[0].Task.Wait();
#endif
            ProcessPendingFiles();
        }

        List<ImportIndex> importIndices = new(ParsedFiles.Count + 1);
        rootIndex.ToList(importIndices);

        List<ParsedFile> sortedParsedFiles = new(ParsedFiles.Count);

        foreach (ImportIndex importIndex in importIndices.Skip(1)) // Skip root
        {
            ParsedFile? found = default;
            foreach (ParsedFile parsedFile in ParsedFiles)
            {
                if (!Utils.ReferenceEquals(parsedFile.Index, importIndex)) continue;
                found = parsedFile;
                break;
            }
            if (!found.HasValue) continue; // fixme: is this correct?
            sortedParsedFiles.Add(found.Value);
        }

        return new()
        {
            ParsedFiles = sortedParsedFiles.ToImmutableArray(),
            ResolvedEntry = resolvedEntry,
            CacheHits = CacheHits.ToImmutableHashSet(),
        };
    }

    public static SourceCodeManagerResult Collect(
        string? file,
        DiagnosticsCollection diagnostics,
        SourceManagerSettings settings,
        ITraceLogger? logger = null)
    {
        SourceCodeManager sourceCodeManager = new(diagnostics, settings, logger);
        return sourceCodeManager.Entry(file is null ? ReadOnlySpan<string>.Empty : new string[] { file }, settings.AdditionalImports);
    }

    public static SourceCodeManagerResult CollectMultiple(
        ReadOnlySpan<string> files,
        DiagnosticsCollection diagnostics,
        SourceManagerSettings settings,
        ITraceLogger? logger = null)
    {
        SourceCodeManager sourceCodeManager = new(diagnostics, settings, logger);
        return sourceCodeManager.Entry(files, settings.AdditionalImports);
    }
}
