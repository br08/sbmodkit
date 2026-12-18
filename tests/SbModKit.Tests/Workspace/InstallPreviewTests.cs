using SbModKit.Core.Domain;
using SbModKit.Install;
using SbModKit.Tests.Interface;
using SbModKit.Workspace;

namespace SbModKit.Tests.Workspace;

public class InstallPreviewTests
{
    [Fact]
    public void A_versao_anterior_do_proprio_pacote_nao_aparece_entre_os_que_continuariam_ligados()
    {
        var installed = Samples.Mod("00_Merged_P/00_Merged_P", Samples.Effects);
        var leaving = Samples.Mod("A_P", Samples.Effects);
        var rival = Samples.Mod("B_P", Samples.Effects);
        var unrelated = Samples.Mod("C_P", Samples.Skills);
        var manifest = Samples.Manifest("00_Merged_P", PackageKind.Merge, Samples.Build) with { Assets = [new ManifestAsset(Samples.Effects, AssetOrigin.Patched, [], 1)] };
        var plan = Samples.InstallPlan("00_Merged_P", leaving);
        // Como no Installer: numa reinstalação, a versão anterior é apagada.
        plan = plan with { Steps = [.. installed.Files.Select(f => new InstallStep(StepKind.Delete, "00_Merged_P", f, "", "hash")), .. plan.Steps] };

        Assert.Equal([rival], InstallPreview.FindOverlapping(plan, manifest, [installed, leaving, rival, unrelated]));
    }
}
