using System.CommandLine;
using System.CommandLine.Help;
using System.Globalization;
using SbModKit.Cli.Commands;
using SbModKit.Workspace;

namespace SbModKit.Cli;

/// <summary>O comando <c>sbmod</c>, com todos os outros dentro.</summary>
internal static class Sbmod
{
    /// <summary>Passa a usar um idioma. Vem antes de <see cref="Create"/>, que já escreve a descrição de cada comando.</summary>
    public static void Speak(Language language)
    {
        Language.Current = language;
        try
        {
            // Os títulos da ajuda e os erros de digitação são do System.CommandLine, que os traz em vários idiomas.
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language.Code);
        }
        catch (CultureNotFoundException)
        {
            // O nome do arquivo de tradução não é o de um idioma conhecido: esses textos ficam em inglês.
        }
    }

    public static RootCommand Create(LanguageSetting language)
    {
        var root = new RootCommand(Tr("SBModKit: inspects, edits and merges Stellar Blade mods."));
        root.Options.OfType<HelpOption>().Single().Description = Tr("Show help and usage information");
        root.Options.OfType<VersionOption>().Single().Description = Tr("Show version information");
        CliContext.AddGlobalOptions(root);
        root.Subcommands.Add(ScanCommand.Create());
        root.Subcommands.Add(DownloadsCommand.Create());
        root.Subcommands.Add(RenameCommand.Create());
        root.Subcommands.Add(FoldersCommand.Create());
        root.Subcommands.Add(VanillaCommand.Create());
        root.Subcommands.Add(DiffCommand.Create());
        root.Subcommands.Add(ConflictsCommand.Create());
        root.Subcommands.Add(EditCommand.Create());
        root.Subcommands.Add(MergeCommand.Create());
        root.Subcommands.Add(RebaseCommand.Create());
        root.Subcommands.Add(InstallCommand.CreateInstall());
        root.Subcommands.Add(InstallCommand.CreateRollback());
        root.Subcommands.Add(ToggleCommand.Create());
        root.Subcommands.Add(UnmergeCommand.Create());
        root.Subcommands.Add(ProfileCommand.Create());
        root.Subcommands.Add(LanguageCommand.Create(language));
        root.Subcommands.Add(LabCommand.Create());
        return root;
    }
}
