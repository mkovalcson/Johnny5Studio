using System.IO;

namespace ServoAnimator;

internal static class EditorPackages
{
    internal static readonly PackageAssetRules Assets = new(
        ModelStorage.PackageTarget, FallApartClip.RelativePath,
        path => FallApartClip.Parse(File.ReadAllText(path)).Links,
        path => UrdfExteriorMeshes.Load(path).Count > 0,
        BeamCommand.DefaultSound, BeamCommand.NoSound,
        FireLaserCommand.DefaultSound, FireLaserCommand.NoSound, FireLaserCommand.BuiltInSounds);

    internal static int Export(string root, string entryFile, string zipFile, ProjectPackageKind kind)
        => ProjectPackage.Export(root, entryFile, zipFile, kind, Assets);

    internal static ProjectPackageImport Prepare(string zipFile, string root, ProjectPackageKind kind, IReadOnlyDictionary<string, string> replacements = null)
        => ProjectPackageImport.Prepare(zipFile, root, kind, Assets, replacements);
}
