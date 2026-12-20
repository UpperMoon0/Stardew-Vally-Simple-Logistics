# Releasing Simple Logistics

The [manifest](../src/manifest.json) is the source of the release version. The public display name is Simple Logistics. Keep the internal ID, DLL name and ZIP folder stable for existing saves.

1. Increase `Version` in the manifest and add `changelog/<version>.md` in the same change. Write player-facing notes, including any upgrade steps. Keep historical details here and current instructions in the [README](../README.md) and [CurseForge description](../CURSEFORGE.md).
2. From the repository root, run `pwsh -File ci/build.ps1 -GamePath "<game folder>"`. Check the ZIP in `release-output` contains only the manifest and DLL under `NsTut.Automation`. Run the [integration checks](../README.md#optional-smapi-integration-checks).
3. Merge the version bump to main. Jenkins builds the package. The central publisher checks the main push, verified build and versioned notes before uploading to [CurseForge project 1884319](https://authors.curseforge.com/#/projects/1884319/files). Wait for confirmation before another main push. A tag alone does not start a release.
4. Verify the file, game compatibility and changelog in CurseForge. If an upload is uncertain, check the project files and publisher receipt before retrying to avoid a duplicate.

Changes to `CURSEFORGE.md` on main sync the project description independently of file releases. Keep its public links accessible without repository access. Manage screenshots separately in the [media gallery](https://authors.curseforge.com/#/projects/1884319/media).
