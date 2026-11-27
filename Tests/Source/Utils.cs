using Vibrissa.Compiler;
using System.Collections.Immutable;
using Vibrissa.Source;
using Vibrissa.Parsing.AST;

namespace Vibrissa.Tests;

static class Utils
{
    public static CompilerSettings GetCompilerSettings(CompilerSettings settings) => new(settings)
    {
        AdditionalImports = ImmutableArray.Create(
            $"{Project.Path}/StandardLibrary/Primitives{LanguageConstants.LanguageExtension}"
        ),
        SourceProviders = ImmutableArray.Create<ISourceProvider>(
            new FileSourceProvider()
            {
                ExtraDirectories = new string[]
                {
                    $"{Project.Path}/StandardLibrary/"
                },
            }
        ),
    };
}
