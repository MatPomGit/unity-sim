"""Offline project checks. Real Unity import and capture are separate gates."""
import json
from pathlib import Path
import unittest
import re

ROOT = Path(__file__).resolve().parents[1]

class StudioTests(unittest.TestCase):
    def test_unity_asset_metadata_is_not_corrupt(self):
        guids = set()
        for path in [*(ROOT / 'Assets').rglob('*.meta'), *(ROOT / 'Packages').rglob('*.meta')]:
            with self.subTest(path=path):
                data = path.read_text(encoding='utf-8-sig')
                self.assertNotIn(chr(0), data)
                matches = re.findall(r'^guid: ([0-9a-f]{32})$', data, re.M)
                self.assertEqual(len(matches), 1)
                self.assertNotIn(matches[0], guids)
                guids.add(matches[0])
        for path in (ROOT / 'Assets').rglob('*.asset'):
            with self.subTest(path=path):
                self.assertTrue(path.read_bytes().strip(bytes([0])))
        ignores = (ROOT / '.gitignore').read_text().splitlines()
        for name in ('UniversalRenderPipelineGlobalSettings.asset', 'DefaultVolumeProfile.asset'):
            self.assertIn('/Assets/' + name, ignores)
            self.assertIn('/Assets/' + name + '.meta', ignores)

    def test_editor_and_pins(self):
        version_fields = dict(line.split(': ', 1) for line in
                              (ROOT / 'ProjectSettings/ProjectVersion.txt').read_text().splitlines()
                              if line.strip())
        version = version_fields['m_EditorVersion']
        manifest = json.loads((ROOT / 'Packages/manifest.json').read_text())['dependencies']
        self.assertRegex(version, r'^6000\.7\.\d+f\d+$')
        self.assertEqual('17.7.0', manifest['com.unity.render-pipelines.universal'])
        self.assertEqual('5.1.8', manifest['com.unity.recorder'])
        names = ['com.matpom.' + suffix for suffix in
                 ('cinematic', 'assets', 'landscape', 'vfx', 'characters',
                  'materials', 'vehicles', 'imaging')]
        self.assertCountEqual(json.loads((ROOT / 'Packages/manifest.json').read_text())['testables'], names)
        self.assertFalse(any(name.startswith('com.matpom.') for name in manifest))
        for name in names:
            self.assertEqual(json.loads((ROOT / 'Packages' / name / 'package.json').read_text())['name'], name)

    def test_verify_renders_dispatches_before_unity_and_without_ffmpeg(self):
        script = (ROOT / 'studio.ps1').read_text()
        block = script.split("if ($Action -in @('Encode','VerifyRenders'))", 1)[1].split('$version =', 1)[0]
        self.assertIn("if ($Action -eq 'VerifyRenders')", block)
        self.assertIn("$encoderArgs += '--verify-only'", block)
        self.assertLess(block.index('} else {'), block.index('Get-Command ffmpeg.exe'))
        self.assertIn("$encoderArgs += @('--') + $ReceiptPath", block)
        self.assertIn('if ($LASTEXITCODE -ne 0)', block)
        self.assertIn('return', block)

    def test_model_intake_is_local_and_batch_callable(self):
        script = (ROOT / 'studio.ps1').read_text()
        self.assertIn("'PrepareModels'", script)
        self.assertIn("MatPom.Assets.Editor.ModelIntake.PrepareInbox", script)
        ignores = (ROOT / '.gitignore').read_text().splitlines()
        for path in ('/Assets/ModelInbox/', '/Assets/PreparedModels/'):
            self.assertIn(path, ignores)

    def test_landscape_batch_action_is_local(self):
        script = (ROOT / 'studio.ps1').read_text()
        self.assertIn("'GenerateLandscape'", script)
        self.assertIn('MatPom.Landscape.Editor.LandscapeBuilder.GenerateFromCommandLine', script)
        self.assertIn('-landscapePreset', script)
        self.assertIn('/Assets/GeneratedLandscapes/', (ROOT / '.gitignore').read_text())

    def test_vfx_batch_action_is_local(self):
        script = (ROOT / 'studio.ps1').read_text()
        self.assertIn("'GenerateVfx'", script)
        self.assertIn('MatPom.Vfx.Editor.VfxBuilder.GenerateFromCommandLine', script)
        self.assertIn('-vfxPreset', script)
        self.assertIn('/Assets/GeneratedVfx/', (ROOT / '.gitignore').read_text())

    def test_character_intake_is_local_and_batch_callable(self):
        script = (ROOT / 'studio.ps1').read_text()
        self.assertIn("'PrepareCharacters'", script)
        self.assertIn('MatPom.Characters.Editor.CharacterIntake.PrepareInbox', script)
        for path in ('/Assets/CharacterInbox/', '/Assets/PreparedCharacters/'):
            self.assertIn(path, (ROOT / '.gitignore').read_text().splitlines())

    def test_material_generation_is_local(self):
        script = (ROOT / 'studio.ps1').read_text()
        self.assertIn("'GenerateMaterials'", script)
        self.assertIn('MatPom.Materials.Editor.MaterialBuilder.GenerateFromCommandLine', script)
        self.assertIn('-materialPreset', script)
        self.assertIn('/Assets/GeneratedMaterials/', (ROOT / '.gitignore').read_text().splitlines())

    def test_integrated_workspace_has_all_library_entrypoints(self):
        script = (ROOT / 'studio.ps1').read_text()
        code = (ROOT / 'Assets/Studio/Editor/StudioWorkspace.cs').read_text()
        for name in ('LandscapeBuilder.GenerateDemo', 'MaterialBuilder.GenerateDemo',
                     'VfxBuilder.GenerateDemo', 'ModelIntake.PrepareDemoAsset',
                     'CharacterIntake.PrepareDemoAsset', 'QueueValidation.Preflight'):
            self.assertIn(name, code)
        self.assertIn('FileMode.CreateNew', code)
        self.assertIn('AssetDatabase.CopyAsset', code)
        self.assertIn('StudioWorkspace.PrepareWorkspace', script)
        self.assertIn('StudioWorkspace.VerifyWorkspace', script)
        self.assertIn('RenderPreview', script)
        self.assertIn('RenderFilm', script)
        self.assertIn('QueueRunner.Start(queue)', code)
        self.assertIn('QueueRunner.Running', code)
        self.assertIn('packages-lock.json', code)
        self.assertIn('ConfirmSavedScenes()', code)
        self.assertIn('/Assets/GeneratedStudio/', (ROOT / '.gitignore').read_text().splitlines())

    def test_vehicle_study_and_imaging_have_distinct_owners(self):
        for name in ('vehicles', 'imaging'):
            self.assertTrue((ROOT / 'Packages' / ('com.matpom.' + name) / 'package.json').is_file())
        code = (ROOT / 'Assets/Studio/Editor/StudioVehicleStudy.cs').read_text()
        self.assertIn('VehicleDemoBuilder.CreateDemoAsset()', code)
        self.assertIn('CameraAnchor', code)
        self.assertIn('CameraOptics.ApplyLens', code)
        self.assertIn('PrepareVehicles', (ROOT / 'studio.ps1').read_text())
        self.assertFalse(any((ROOT / 'Assets').rglob('NeuralFinishing.cs')))

    def test_review_queue_uses_film_quality_at_1080p(self):
        code = (ROOT / 'Assets/Studio/Editor/StudioWorkspace.cs').read_text()
        self.assertIn('reviewQueue = folder + "/ReviewQueue.asset"', code)
        self.assertRegex(code, r'id = "garden-review"[^;]*mode = CinematicMode.Film,[^;]*width = 1920, height = 1080')
        self.assertIn('Preflight(workspace.reviewQueue)', code)
        self.assertIn('workspace.previewQueue, workspace.reviewQueue, workspace.filmQueue', code)
        self.assertIn("RenderReview", (ROOT / 'studio.ps1').read_text())
        self.assertIn("RenderReview", (ROOT / 'Assets/Studio/Editor/StudioWorkspaceWindow.cs').read_text())

    def test_reference_visuals_are_local_and_opt_in(self):
        script = (ROOT / 'studio.ps1').read_text()
        code = (ROOT / 'Assets/Studio/Editor/StudioWorkspace.cs').read_text()
        self.assertIn("'ImportVisuals'", script)
        self.assertIn('MatPom.Materials.Editor.ReferencePaletteIntake.ImportFromCommandLine', script)
        self.assertIn('$ReferenceProject', script)
        self.assertIn('ApplyReferencePalette', code)
        self.assertIn('ReferencePaletteIntake.GenerateDefault()', code)
        self.assertIn('CompleteReference', code)
        self.assertIn('COMPLETE: ', code)
        self.assertIn('Reference-Default', code)
        self.assertIn('report.txt', code)
        self.assertIn('/Assets/GeneratedMaterials/Reference-*/', (ROOT / '.gitignore').read_text().splitlines())

    def test_project_version_is_canonical_for_bootstrap(self):
        code = (ROOT / 'Assets/Studio/Editor/StudioBootstrap.cs').read_text()
        version = (ROOT / 'ProjectSettings/ProjectVersion.txt').read_text().splitlines()[0].split(': ', 1)[1]
        component = json.loads((ROOT / 'config/component.json').read_text())
        self.assertIn('VerifyEditorVersion(File.ReadAllText("ProjectSettings/ProjectVersion.txt"), Application.unityVersion)', code)
        self.assertNotRegex(code, r'Application\.unityVersion\s*[!=]=\s*"6000\.')
        self.assertEqual('Unity ' + version, component['runtime'])

    def test_bootstrap_prepares_saved_context_before_additive_creation(self):
        code = (ROOT / 'Assets/Studio/Editor/StudioBootstrap.cs').read_text()
        self.assertLess(code.index('EnsureAdditiveSceneContext(Application.isBatchMode);'),
                        code.index('CreateDemo();'))
        self.assertIn('string.IsNullOrEmpty(scene.path)', code)
        self.assertIn('!allowDirtyUntitled && untitled.Any(scene => scene.isDirty)', code)
        self.assertIn('AssetDatabase.GenerateUniqueAssetPath(path)', code)
        self.assertIn('EditorSceneManager.SaveScene(scene, target)', code)
        self.assertNotIn('EditorSceneManager.OpenScene(path, OpenSceneMode.Single)', code)
        workspace = (ROOT / 'Assets/Studio/Editor/StudioWorkspace.cs').read_text()
        render = workspace.split('static void RenderWorkspace(Func<Workspace, string> queuePath)', 1)[1]
        self.assertLess(render.index('bool selectWorkspace'), render.index('var workspace = Prepare(false)'))
        self.assertLess(render.index('var workspace = Prepare(false)'), render.index('if (selectWorkspace)'))
        self.assertIn('EditorSceneManager.OpenPreviewScene(DemoPath)', code)
        self.assertIn('EditorSceneManager.ClosePreviewScene(scene)', code)
        self.assertIn('ActivateNewAdditiveScene(ref scene, stagingPath)', code)
        self.assertIn('EditorSceneManager.SaveScene(scene, stagingPath)', code)
        self.assertIn('EditorSceneManager.OpenScene(stagingPath, OpenSceneMode.Additive)', code)
        self.assertIn('scene.isLoaded && SceneManager.GetActiveScene() == scene', code)
        self.assertIn('StudioBootstrap.TryActivateScene(scene)', workspace)
        self.assertIn('/Assets/GeneratedStudio/', (ROOT / '.gitignore').read_text())

    def test_recommended_profiles_are_applied_explicitly(self):
        bootstrap = (ROOT / 'Assets/Studio/Editor/StudioBootstrap.cs').read_text()
        script = (ROOT / 'studio.ps1').read_text()
        self.assertIn('ConfigureProfiles', script)
        self.assertIn('StudioBootstrap.ApplyRecommendedProfiles', script)
        init = bootstrap.split('public static void Initialize()', 1)[1].split('public static void VerifyEditorVersion', 1)[0]
        self.assertIn('if (profiles == null)', init)
        self.assertNotIn('ApplyRecommendedProfiles()', init)
        self.assertIn('renderer.postProcessData = postProcess;', bootstrap)
        self.assertIn('RenderingMode.ForwardPlus', bootstrap)
        self.assertIn('Default renderer differs from Studio profile', bootstrap)
        self.assertIn('if (QueueRunner.Running || EditorApplication.isPlayingOrWillChangePlaymode)', bootstrap)

    def test_workspace_fingerprint_and_preflight_have_one_owner_per_operation(self):
        code = (ROOT / 'Assets/Studio/Editor/StudioWorkspace.cs').read_text()
        lookup = code.split('static Workspace Existing(string expectedFingerprint)', 1)[1].split('static Workspace RequireExisting()', 1)[0]
        self.assertIn('ValidatePaths(value, expectedFingerprint)', lookup)
        self.assertNotIn('Fingerprint(', lookup)
        self.assertNotIn('ReferencePalette()', lookup)
        prepare = code.split('public static Workspace Prepare(bool fresh)', 1)[1].split('static float Ground', 1)[0]
        self.assertIn('var existing = fresh ? null : Existing(fingerprint)', prepare)
        self.assertIn('referencePalette = reference', prepare)
        self.assertIn('ValidatePaths(workspace, Fingerprint(ReferencePalette()))', prepare)
        self.assertNotIn('StudioBootstrap.Verify()', prepare)
        self.assertLess(prepare.index('PreflightQueues(workspace)'), prepare.index('FileMode.CreateNew'))
        verify = code.split('public static void VerifyWorkspace()', 1)[1]
        self.assertIn('StudioBootstrap.Verify()', verify)
        self.assertIn('PreflightQueues(workspace)', verify)
        self.assertEqual(1, code.count('Preflight(workspace.reviewQueue)'))

    def test_scene_confirmation_and_generator_dispatch_are_shared(self):
        bootstrap = (ROOT / 'Assets/Studio/Editor/StudioBootstrap.cs').read_text()
        workspace = (ROOT / 'Assets/Studio/Editor/StudioWorkspace.cs').read_text()
        self.assertEqual(1, (bootstrap + workspace).count('SaveCurrentModifiedScenesIfUserWantsTo()'))
        self.assertIn('StudioBootstrap.ConfirmSavedScenes("replacing the current scene")', workspace)
        self.assertIn('ConfirmSavedScenes("opening the demo")', bootstrap)
        script = (ROOT / 'studio.ps1').read_text()
        generator = script.split('function Invoke-Generator(', 1)[1].split("if ($Action -eq 'GenerateLandscape')", 1)[0]
        self.assertLess(generator.index('Get-PresetArguments'), generator.index('StudioBootstrap.Initialize'))
        self.assertLess(generator.index('StudioBootstrap.Initialize'), generator.index('Invoke-EditorJob $method $extra'))
        for method in ('LandscapeBuilder.GenerateFromCommandLine', 'VfxBuilder.GenerateFromCommandLine',
                       'MaterialBuilder.GenerateFromCommandLine'):
            self.assertRegex(script, r"Invoke-Generator '[^']+" + re.escape(method) + r"'")

    def test_workspace_acceptance_repeats_prepare_and_checks_lock(self):
        script = (ROOT / 'studio.ps1').read_text()
        code = (ROOT / 'Assets/Studio/Editor/StudioWorkspace.cs').read_text()
        first = "StudioWorkspace.PrepareWorkspaceForAcceptance"
        second = "StudioWorkspace.VerifyWorkspaceReuse"
        self.assertLess(script.index(first), script.index(second))
        for method in (first, second):
            self.assertIn(method + "' $receiptArgument", script)
        self.assertIn("workspace-$receiptId.txt", script)
        self.assertIn("$acceptanceLockHash", script)
        self.assertIn("UPM lockfile changed during workspace acceptance", script)
        self.assertIn("File.ReadAllLines(AcceptanceReceiptPath())", code)
        self.assertIn("VerifyWorkspaceSnapshot(expected, before)", code)
        self.assertIn("VerifyWorkspaceSnapshot(expected, after)", code)
        self.assertIn("VerifyWorkspaceSnapshot(expected, verified)", code)
        self.assertLess(code.index("VerifyWorkspaceSnapshot(expected, before)"),
                        code.index("var after = Prepare(false)"))
        self.assertIn("expected.SequenceEqual(WorkspaceSnapshot(workspace))", code)

    def test_editmode_requires_studio_and_library_assemblies(self):
        script = (ROOT / 'studio.ps1').read_text()
        asmdef = json.loads((ROOT / 'Assets/Studio/Tests/EditMode/UnityStudio.Tests.EditMode.asmdef').read_text())
        self.assertIn("$expectedAssemblies = @('" + asmdef['name'] + "')", script)
        self.assertIn('$expectedAssemblies += "MatPom.$title.Editor.Tests"', script)
        self.assertIn('foreach ($assembly in $expectedAssemblies)', script)
        self.assertIn("$_.result -eq 'Passed' -and [int]$_.passed -gt 0", script)
        self.assertIn('if ($matching.Count -eq 0) { throw', script)

    def test_imaging_editmode_assembly_matches_consumer_result(self):
        script = (ROOT / 'studio.ps1').read_text()
        # The Unity consumer XML names this assembly MatPom.Imaging.Tests.dll.
        mapping = re.search(
            r"if \(\$package -eq 'com\.matpom\.imaging'\) \{"
            r"[^}]*\$expectedAssemblies \+= 'MatPom\.Imaging\.Tests'\s+continue\s+\}",
            script,
        )
        self.assertIsNotNone(mapping)
        self.assertLess(mapping.end(), script.index('$expectedAssemblies += "MatPom.$title.Editor.Tests"'))

    def test_windows_entrypoints(self):
        script = (ROOT / 'studio.ps1').read_text()
        code = (ROOT / 'Assets/Studio/Editor/StudioBootstrap.cs').read_text()
        workspace = (ROOT / 'Assets/Studio/Editor/StudioWorkspace.cs').read_text()
        self.assertIn('MatPom.Studio.Editor.StudioBootstrap.Initialize', script)
        for name in ('Initialize', 'Verify'):
            self.assertIn('StudioBootstrap.' + name + '()', workspace)
            self.assertIn('public static void ' + name + '()', code)
        self.assertIn('ExitCode', script)
        self.assertIn('AssetDatabase.LoadAssetAtPath', code)
        self.assertIn('SceneTemplateService.CreateTemplateFromScene', code)
        self.assertIn('m_LocalRotation.x', code)
        self.assertIn('AnimationUtility.SetEditorCurves', code)
        self.assertIn('director.playOnAwake = false', code)
        self.assertIn('-runTests -testPlatform EditMode', script)
        for field in ('passed', 'skipped', 'inconclusive'):
            self.assertIn(f"$report.'test-run'.{field}", script)
        self.assertIn('NewSceneMode.Additive', code)
        self.assertIn('outputs/', (ROOT / '.gitignore').read_text())

    def test_unity_cli_execute_playtests_and_nographics_guards(self):
        script = (ROOT / 'studio.ps1').read_text()
        self.assertIn("'PlayTests'", script)
        self.assertIn("'Execute'", script)
        self.assertIn('[string]$ExecuteMethod', script)
        self.assertIn('[string[]]$UnityArgs', script)
        self.assertIn('[switch]$NoGraphics', script)
        self.assertIn('-ForceD3D11 and -NoGraphics are mutually exclusive.', script)
        self.assertIn("-NoGraphics is not supported for interactive or rendering action", script)
        self.assertIn('-testPlatform PlayMode', script)
        asmdef = json.loads((ROOT / 'Assets/Studio/Tests/PlayMode/UnityStudio.Tests.PlayMode.asmdef').read_text())
        self.assertIn(f"$assembly = '{asmdef['name']}'", script)
        self.assertIn('Invoke-EditorJob $ExecuteMethod $extra', script)
        self.assertIn('Format-UnityExtraArgs', script)

if __name__ == '__main__':
    unittest.main()
