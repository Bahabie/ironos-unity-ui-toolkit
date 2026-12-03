// =============================================================================
// SettingsAppView.cs
// Iron Legacy: Industrial Rise
// Phase 3.8 — OS Polish & Missing Apps
// =============================================================================
//
// PURPOSE:
//   Concrete Passive View for the System Configuration & Settings window.
//   Owns no business logic. Clones App_Settings.uxml into WindowContent.
//   Queries all VisualElement references ONCE in constructor (Zero-GC hot path).
//
// UI TOOLKIT COMPLIANCE:
//   LAW 1: No PanelRenderer / UIDocument — cloned directly into existing window.
//   LAW 2: All backgrounds use literal hex styles from IronOS_Theme.uss.
//   LAW 3: Verifies child count > 0 after CloneTree.
//
// =============================================================================

using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace IronLegacy.UI.IronOS.Views
{
    /// <summary>
    /// Passive View for the System Settings floating window.
    /// Plain C# class — NOT a MonoBehaviour.
    /// </summary>
    public sealed class SettingsAppView
    {
        // ── Root container ───────────────────────────────────────────────────
        public VisualElement Root { get; }

        // ── Queried VisualElement references ─────────────────────────────────
        private readonly Slider        _masterSlider;
        private readonly Label         _masterValLabel;
        private readonly Slider        _musicSlider;
        private readonly Label         _musicValLabel;
        private readonly Slider        _sfxSlider;
        private readonly Label         _sfxValLabel;
        private readonly DropdownField _qualityDropdown;
        private readonly Toggle        _fullscreenToggle;
        private readonly Label         _fullscreenValLabel;
        private readonly Button        _resetBtn;
        private readonly Button        _applyBtn;

        // ── Event hooks for Presenter ─────────────────────────────────────────
        public event Action<float>  OnMasterVolumeChanged;
        public event Action<float>  OnMusicVolumeChanged;
        public event Action<float>  OnSFXVolumeChanged;
        public event Action<string> OnQualityChanged;
        public event Action<bool>   OnFullscreenChanged;
        public event Action         OnApplyClicked;
        public event Action         OnResetClicked;

        public SettingsAppView(VisualElement parent, VisualTreeAsset template)
        {
            if (template == null)
            {
                Debug.LogError("[SettingsAppView] Template is null. LAW 3 violation.");
                return;
            }

            var container = new VisualElement();
            template.CloneTree(container);

            if (container.childCount == 0)
            {
                Debug.LogError("[SettingsAppView] Template produced empty visual tree. LAW 3.");
                return;
            }

            Root = container[0];
            container.Remove(Root);
            parent.Add(Root);

            // Query elements once
            _masterSlider       = Root.Q<Slider>("MasterVolumeSlider");
            _masterValLabel     = Root.Q<Label>("MasterVolumeVal");
            _musicSlider        = Root.Q<Slider>("MusicVolumeSlider");
            _musicValLabel      = Root.Q<Label>("MusicVolumeVal");
            _sfxSlider          = Root.Q<Slider>("SFXVolumeSlider");
            _sfxValLabel        = Root.Q<Label>("SFXVolumeVal");
            _qualityDropdown    = Root.Q<DropdownField>("GraphicsQualityDropdown");
            _fullscreenToggle   = Root.Q<Toggle>("FullscreenToggle");
            _fullscreenValLabel = Root.Q<Label>("FullscreenVal");
            _resetBtn           = Root.Q<Button>("SettingsResetBtn");
            _applyBtn           = Root.Q<Button>("SettingsApplyBtn");

            // Wire input callbacks
            _masterSlider?.RegisterValueChangedCallback(evt =>
            {
                int val = Mathf.RoundToInt(evt.newValue);
                if (_masterValLabel != null) _masterValLabel.text = $"{val}%";
                OnMasterVolumeChanged?.Invoke(evt.newValue);
            });

            _musicSlider?.RegisterValueChangedCallback(evt =>
            {
                int val = Mathf.RoundToInt(evt.newValue);
                if (_musicValLabel != null) _musicValLabel.text = $"{val}%";
                OnMusicVolumeChanged?.Invoke(evt.newValue);
            });

            _sfxSlider?.RegisterValueChangedCallback(evt =>
            {
                int val = Mathf.RoundToInt(evt.newValue);
                if (_sfxValLabel != null) _sfxValLabel.text = $"{val}%";
                OnSFXVolumeChanged?.Invoke(evt.newValue);
            });

            _qualityDropdown?.RegisterValueChangedCallback(evt =>
            {
                OnQualityChanged?.Invoke(evt.newValue);
            });

            _fullscreenToggle?.RegisterValueChangedCallback(evt =>
            {
                if (_fullscreenValLabel != null) _fullscreenValLabel.text = evt.newValue ? "ON" : "OFF";
                OnFullscreenChanged?.Invoke(evt.newValue);
            });

            if (_resetBtn != null)
                _resetBtn.clicked += () => OnResetClicked?.Invoke();

            if (_applyBtn != null)
                _applyBtn.clicked += () => OnApplyClicked?.Invoke();
        }

        public void SetMasterVolume(float value)
        {
            if (_masterSlider != null) _masterSlider.SetValueWithoutNotify(value);
            if (_masterValLabel != null) _masterValLabel.text = $"{Mathf.RoundToInt(value)}%";
        }

        public void SetMusicVolume(float value)
        {
            if (_musicSlider != null) _musicSlider.SetValueWithoutNotify(value);
            if (_musicValLabel != null) _musicValLabel.text = $"{Mathf.RoundToInt(value)}%";
        }

        public void SetSFXVolume(float value)
        {
            if (_sfxSlider != null) _sfxSlider.SetValueWithoutNotify(value);
            if (_sfxValLabel != null) _sfxValLabel.text = $"{Mathf.RoundToInt(value)}%";
        }

        public void SetQuality(string quality)
        {
            if (_qualityDropdown != null) _qualityDropdown.SetValueWithoutNotify(quality);
        }

        public void SetFullscreen(bool isFullscreen)
        {
            if (_fullscreenToggle != null) _fullscreenToggle.SetValueWithoutNotify(isFullscreen);
            if (_fullscreenValLabel != null) _fullscreenValLabel.text = isFullscreen ? "ON" : "OFF";
        }
    }
}
