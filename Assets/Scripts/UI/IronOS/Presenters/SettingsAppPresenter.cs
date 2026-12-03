// =============================================================================
// SettingsAppPresenter.cs
// Iron Legacy: Industrial Rise
// Phase 3.8 — OS Polish & Missing Apps
// =============================================================================
//
// PURPOSE:
//   Concrete Presenter driving the Settings floating window.
//   Binds SettingsAppView events to runtime settings (AudioListener, QualitySettings, Screen).
//
// LAPSED LISTENER COMPLIANCE (LAW 4):
//   Subscribes in Initialize() to SettingsAppView events.
//   Unsubscribes in OnDispose() when window closes.
//
// =============================================================================

using System;
using UnityEngine;
using IronLegacy.UI.IronOS.Views;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Concrete Presenter driving the System Settings floating window.
    /// Implements <see cref="IDisposable"/> via <see cref="BasePresenter"/>.
    /// </summary>
    public sealed class SettingsAppPresenter : BasePresenter
    {
        private readonly SettingsAppView _view;
        private const string k_LogTag = "[SettingsAppPresenter]";

        private const float  k_DefaultMasterVolume = 80f;
        private const float  k_DefaultMusicVolume  = 70f;
        private const float  k_DefaultSFXVolume    = 90f;
        private const string k_DefaultQuality      = "High";
        private const bool   k_DefaultFullscreen   = true;

        public SettingsAppPresenter(SettingsAppView view)
        {
            _view = view;
        }

        public override void Initialize()
        {
            base.Initialize();

            // Populate current values
            float currentMaster = AudioListener.volume * 100f;
            _view.SetMasterVolume(currentMaster > 0f ? currentMaster : k_DefaultMasterVolume);
            _view.SetMusicVolume(k_DefaultMusicVolume);
            _view.SetSFXVolume(k_DefaultSFXVolume);
            _view.SetQuality(k_DefaultQuality);
            _view.SetFullscreen(Screen.fullScreen);

            // Wire view events
            _view.OnMasterVolumeChanged += HandleMasterVolumeChanged;
            _view.OnMusicVolumeChanged  += HandleMusicVolumeChanged;
            _view.OnSFXVolumeChanged    += HandleSFXVolumeChanged;
            _view.OnQualityChanged      += HandleQualityChanged;
            _view.OnFullscreenChanged   += HandleFullscreenChanged;
            _view.OnApplyClicked        += HandleApply;
            _view.OnResetClicked        += HandleReset;

            Debug.Log($"{k_LogTag} Initialized successfully.");
        }

        protected override void OnDispose()
        {
            // LAW 4: mirror event subscriptions
            _view.OnMasterVolumeChanged -= HandleMasterVolumeChanged;
            _view.OnMusicVolumeChanged  -= HandleMusicVolumeChanged;
            _view.OnSFXVolumeChanged    -= HandleSFXVolumeChanged;
            _view.OnQualityChanged      -= HandleQualityChanged;
            _view.OnFullscreenChanged   -= HandleFullscreenChanged;
            _view.OnApplyClicked        -= HandleApply;
            _view.OnResetClicked        -= HandleReset;

            Debug.Log($"{k_LogTag} Disposed — all view subscriptions removed.");
        }

        private void HandleMasterVolumeChanged(float val)
        {
            AudioListener.volume = Mathf.Clamp01(val / 100f);
        }

        private void HandleMusicVolumeChanged(float val)
        {
            // Stubbed for future audio mixer integration
        }

        private void HandleSFXVolumeChanged(float val)
        {
            // Stubbed for future audio mixer integration
        }

        private void HandleQualityChanged(string quality)
        {
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], quality, StringComparison.OrdinalIgnoreCase))
                {
                    QualitySettings.SetQualityLevel(i, applyExpensiveChanges: true);
                    break;
                }
            }
        }

        private void HandleFullscreenChanged(bool isFullscreen)
        {
            Screen.fullScreen = isFullscreen;
        }

        private void HandleReset()
        {
            _view.SetMasterVolume(k_DefaultMasterVolume);
            _view.SetMusicVolume(k_DefaultMusicVolume);
            _view.SetSFXVolume(k_DefaultSFXVolume);
            _view.SetQuality(k_DefaultQuality);
            _view.SetFullscreen(k_DefaultFullscreen);

            AudioListener.volume = k_DefaultMasterVolume / 100f;
            Screen.fullScreen = k_DefaultFullscreen;

            Debug.Log($"{k_LogTag} Configuration reset to defaults.");
        }

        private void HandleApply()
        {
            Debug.Log($"{k_LogTag} Applied system configuration.");
        }
    }
}
