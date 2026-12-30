using System;
using System.Linq;
using Awaken.TG.Main.Cameras;
using Awaken.TG.Main.Heroes;
using Awaken.TG.Main.UI.HeroCreator.ViewComponents;
using Awaken.TG.Main.UI.RawImageRendering;
using Awaken.TG.MVC;
using Awaken.TG.MVC.UI.Handlers.States;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace BlunderQOL;

// The live 3D character. This is the figure from the game's own inventory screen, which dresses itself from what the hero wears
// and changes as the gear does. There it takes over the main camera; here a second camera films it into a picture for the window.
internal static class Mirror
{
    const int Layer = 5;     // the game puts the figure and its gear on this layer
    // The game's own passes after post-processing draw with the depth of the whole screen, which doesn't fit a small picture: an error for every frame. A figure needs none of them.
    // Shadows and light shafts are shared with the main camera, and working them out for a second one made the game's own flicker. The figure's lamps cast no shadows, so it needs neither.
    internal static void Plain(HDAdditionalCameraData d, bool figure = true)
    {
        var over = d.renderingPathCustomFrameSettingsOverrideMask; var mask = d.customRenderingSettings ? over.mask : default; var set = d.m_RenderingPathCustomFrameSettings;
        foreach (var f in new[] { FrameSettingsField.CustomPass, FrameSettingsField.AfterPostprocess, FrameSettingsField.CustomPostProcess }) { mask[(uint)f] = true; set.SetEnabled(f, false); }
        foreach (var f in new[] { FrameSettingsField.Volumetrics, FrameSettingsField.ReprojectionForVolumetrics, FrameSettingsField.ShadowMaps, FrameSettingsField.ContactShadows, FrameSettingsField.ScreenSpaceShadows }) { if (!figure && f == FrameSettingsField.ShadowMaps) continue; mask[(uint)f] = true; set.SetEnabled(f, false); }
        over.mask = mask; d.renderingPathCustomFrameSettingsOverrideMask = over; d.m_RenderingPathCustomFrameSettings = set; d.customRenderingSettings = true;
        var now = d.m_RenderingPathCustomFrameSettings; _log.LogInfo($"Small camera: custom passes {now.IsEnabled(FrameSettingsField.CustomPass)}, late objects {now.IsEnabled(FrameSettingsField.AfterPostprocess)}, shadows {now.IsEnabled(FrameSettingsField.ShadowMaps)}, light shafts {now.IsEnabled(FrameSettingsField.Volumetrics)}, override {d.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)FrameSettingsField.CustomPass]}");
    }

    static ManualLogSource _log; static HeroRenderer _figure; static VHeroRenderer _view; static GameObject _camGo; static Camera _cam, _main; static RenderTexture _tex;
    static bool _shown, _open, _failed, _hidLayer, _window, _held; static Vector3 _front, _local; static Quaternion _stance; static float _zoom = 1f, _since;

    internal static Texture Picture => _shown && _window ? _tex : null;
    internal static Transform Body => _shown && _view != null && _view.BodyInstance != null ? _view.BodyInstance.transform : null;
    internal static Vector3 Front => Body == null ? Vector3.forward : Body.TransformDirection(_local);
    internal static Camera Cam => _cam;
    internal static string State => $"open {_open} view {_view != null} body {_view != null && _view.BodyLoaded} shown {_shown} failed {_failed}";

    internal static void Load(ManualLogSource l)
    {
        _log = l;
        new Harmony("blunderqol.mirror").Patch(AccessTools.Method(typeof(VHeroRenderer), nameof(VHeroRenderer.AfterBodyInstanceInitialized)), prefix: new HarmonyMethod(typeof(Mirror), nameof(BodyReady)));
        try { new Harmony("blunderqol.mirror.late").Patch(AccessTools.Method(typeof(VHeroRenderer), nameof(VHeroRenderer.AfterBodyInstanceInitialized)), finalizer: new HarmonyMethod(typeof(Mirror), nameof(BodyTooSoon))); }
        catch (Exception e) { _log.LogWarning("The inventory's figure keeps the game's own timing: " + e.Message); }
    }

    // Our figure keeps the hero's model loaded, so the inventory's own one can be there before its screen is, and the game fails to connect the two. Then it is done a moment later.
    static VHeroRenderer _early; static float _earlyAt; static int _tries;
    static Exception BodyTooSoon(Exception __exception, VHeroRenderer __instance) { if (__exception != null) { _early = __instance; _earlyAt = Time.unscaledTime; _tries = 0; } return null; }
    internal static void Connect()
    {
        if (_early is null) return; if (!_early || _early.HasBeenDiscarded || Time.unscaledTime - _earlyAt > 3f) { if (_early && !_early.HasBeenDiscarded) _log.LogInfo($"The inventory's figure can't be turned, {_tries} tries"); _early = null; return; }
        if (!_early.BodyLoaded || _early.BodyInstance == null || _early.GenericTarget == null) return;
        _tries++;
        try
        {
            var r = _early._rotatable; if (r == null) { r = _early.BodyInstance.GetComponent<RotatableObject>(); if (r == null) r = _early.BodyInstance.AddComponent<RotatableObject>(); _early._rotatable = r; }
            var target = _early.GenericTarget.TryCast<HeroRenderer>(); if (target == null) { _early = null; return; }
            target.SetupRotatableArea(r); _log.LogInfo($"The inventory's figure can be turned, after {Time.unscaledTime - _earlyAt:0.00}s"); _early = null;
        }
        catch { }      // its screen is still being made
    }

    // The game goes on to look for the inventory screen's turning area, which does not exist here.
    static bool BodyReady(VHeroRenderer __instance, GameObject instance)
    {
        if (!_open || _figure == null || __instance.GenericTarget == null || __instance.GenericTarget.Pointer != _figure.Pointer) return true;
        try { var r = instance.GetComponent<RotatableObject>(); __instance._rotatable = r != null ? r : instance.AddComponent<RotatableObject>(); }
        catch (Exception e) { Fail(e); }
        return false;
    }

    // The figure is shared: the Character window and the portrait beside the bars can each ask for it.
    internal static void Open() { if (_failed) return; _window = true; Start(); if (_shown && Body != null) { Body.localRotation = _stance; _front = Front; } }
    internal static void Hold(bool on) { if (_held == on || _failed) return; _held = on; if (on) Start(); else if (!_window) Stop(); }
    internal static void Close()
    {
        if (!_window) return; _window = false; _zoom = 1f; if (!_held) { Stop(); return; }
        if (_cam != null) _cam.enabled = false; if (Body != null) Body.localRotation = _stance;
    }

    static void Start()
    {
        if (_open || _failed || Hero.Current == null) return;
        try
        {
            _open = true; _shown = false; _since = Time.unscaledTime; _main = World.Only<GameCamera>().MainCamera;
            _figure = UIStateStack.Instance.AddElement(new HeroRenderer(null, true));
            // The game has just pointed the main camera at the figure. Take those settings for ours, then hand the main camera back within the same frame.
            var hd = _main.GetComponent<HDAdditionalCameraData>(); int mask = _main.cullingMask; var volumes = hd.volumeLayerMask;
            var grab = _figure.TryGetElement<GameCameraUIOverride>(); if (grab != null) grab.Discard();
            _hidLayer = (_main.cullingMask & (1 << Layer)) != 0; if (_hidLayer) _main.cullingMask &= ~(1 << Layer);
            FindView(); _nextDim = 0f; Dim();
            _tex = new RenderTexture(800, 1040, 24, RenderTextureFormat.ARGB32) { name = "BlunderFigure", hideFlags = HideFlags.HideAndDontSave }; _tex.Create();
            _camGo = new GameObject("BlunderQOLMirror") { hideFlags = HideFlags.HideAndDontSave }; UnityEngine.Object.DontDestroyOnLoad(_camGo);
            _cam = _camGo.AddComponent<Camera>(); _cam.enabled = false; _cam.CopyFrom(_main);
            var mine = _camGo.AddComponent<HDAdditionalCameraData>(); hd.CopyTo(mine);
            mine.volumeLayerMask = volumes; mine.allowDynamicResolution = false; mine.allowDeepLearningSuperSampling = false; mine.allowFidelityFX2SuperResolution = false;
            try { Plain(mine); } catch (Exception e) { Windows.Warn("the small camera's settings", e); }
            mine.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            mine.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color; mine.backgroundColorHDR = new Color(.012f, .012f, .014f, 1f);
            _cam.cullingMask = mask | (1 << Layer); _cam.allowDynamicResolution = false; _cam.usePhysicalProperties = false; _cam.fieldOfView = 26f; _cam.nearClipPlane = .1f; _cam.farClipPlane = 60f;
            _cam.rect = new Rect(0, 0, 1, 1); _cam.targetTexture = _tex; _cam.aspect = 800f / 1040f;
        }
        catch (Exception e) { Fail(e); }
    }

    // The figure stands near the hero with lamps of its own. They leave the world's surfaces alone, but fog and dust would catch them: a glow hanging in the air.
    static float _nextDim; static bool _dimTold; static int _shadeTold;
    static void Dim()
    {
        if (_view == null || Time.unscaledTime < _nextDim) return; _nextDim = Time.unscaledTime + .5f;
        var all = _view.GetComponentsInChildren<HDAdditionalLightData>(true).ToList(); void More(Transform t) { if (t != null && !t.IsChildOf(_view.transform)) all.AddRange(t.GetComponentsInChildren<HDAdditionalLightData>(true)); }
        More(_view.enviroHost); if (_view.BodyInstance != null) More(_view.BodyInstance.transform);
        foreach (var l in all)
        {
            if (l == null) continue; if (!_dimTold) { var lamp = l.GetComponent<Light>(); _log.LogInfo($"Figure's lamp {l.name}: {(lamp == null ? "no light" : $"{lamp.type}, {lamp.intensity:0}, range {lamp.range:0.0}, on {lamp.isActiveAndEnabled}")}, lights layers {(int)l.lightlayersMask:X}, fog {l.affectsVolumetric}"); }
            // One of them is a sun. With shadows of its own it competes with the real one, and the light in the world strobes.
            var bulb = l.GetComponent<Light>(); if (bulb != null && bulb.shadows != LightShadows.None) { if (_shadeTold++ < 8) _log.LogInfo($"Figure's lamp {l.name} no longer casts shadows"); l.EnableShadows(false); bulb.shadows = LightShadows.None; }
            if (l.interactsWithSky) l.interactsWithSky = false;
            if (l.affectsVolumetric) l.affectsVolumetric = false; if (l.volumetricDimmer > 0f) l.volumetricDimmer = 0f;
        }
        if (all.Count > 0) _dimTold = true;
    }

    static void FindView()
    {
        if (_view != null) return;
        _view = _figure.View<VHeroRenderer>(); if (_view == null) return;
        if (_view.enviroCam != null) _view.enviroCam.enabled = false;      // or it would steer the main camera
    }

    internal static void Tick()
    {
        if (!_open) return;
        try
        {
            FindView(); Dim();
            if (_view == null || !_view.BodyLoaded || _view.BodyInstance == null) { if (Time.unscaledTime - _since > 20f) Fail(new Exception("the figure did not load: " + State)); return; }
            var body = _view.BodyInstance.transform;
            if (!_shown)
            {
                _view.SetExternalHeroVisibility(true); _view.SetViewTargetInstant(HeroRenderer.Target.Hero); _view.HideForegroundQuad();
                var to = _view.cameraTransform.position - body.position; to.y = 0f; _front = to.sqrMagnitude > .01f ? to.normalized : body.forward; _local = body.InverseTransformDirection(_front); _stance = body.localRotation;
                _shown = true;
                _log.LogInfo($"Character figure ready after {Time.unscaledTime - _since:0.0}s, layer {_view.BodyInstance.layer}, main camera had its layer {_hidLayer}");
            }
            _cam.enabled = _window;
            if (!_window) { var hero = Hero.Current; if (hero != null && (hero.Coords - body.position).sqrMagnitude > 400f) _view.TeleportEnviroToHeroPosition(); return; }      // so it stays where the world is loaded
            float tall = 1.85f, far = tall * .5f / Mathf.Tan(13f * Mathf.Deg2Rad) * 1.12f / _zoom; var mid = body.position + Vector3.up * Mathf.Lerp(.93f, 1.35f, Mathf.Clamp01(_zoom - 1f));
            _camGo.transform.position = mid + _front * far + Vector3.up * .12f; _camGo.transform.LookAt(mid);
        }
        catch (Exception e) { Fail(e); }
    }

    internal static void Turn(float degrees) { if (_shown && _view != null && _view.BodyInstance != null) _view.BodyInstance.transform.Rotate(0f, degrees, 0f); }
    internal static void Zoom(int by) => _zoom = Mathf.Clamp(_zoom + by * .15f, 1f, 2.6f);

    static void Stop()
    {
        if (!_open) return;
        _open = _shown = false; _zoom = 1f;
        try { if (_cam != null) { _cam.enabled = false; _cam.targetTexture = null; } } catch { }
        try { if (_figure != null && !_figure.HasBeenDiscarded) _figure.Discard(); } catch (Exception e) { _log.LogWarning("Could not put the figure away: " + e); }
        if (_hidLayer && _main != null) _main.cullingMask |= 1 << Layer;
        _hidLayer = false; if (_camGo != null) UnityEngine.Object.Destroy(_camGo); if (_tex != null) { _tex.Release(); UnityEngine.Object.Destroy(_tex); }
        _figure = null; _view = null; _camGo = null; _cam = null; _tex = null;
    }

    static void Fail(Exception e) { _failed = true; _log.LogError("The 3D character is off for this session: " + e); _window = _held = false; Stop(); }
}
