// =============================================================================
// WorkshopAppPresenter.cs
// Iron Legacy: Industrial Rise
// Phase 3.8 — OS Polish & Missing Apps
// =============================================================================
//
// PURPOSE:
//   Concrete Presenter for the Workshop Telemetry floating-window app.
//   Binds WorkshopManager events to WorkshopAppView.
//
// LAPSED LISTENER COMPLIANCE (LAW 4):
//   Subscribes in Initialize() to WorkshopManager.Instance.OnCleanlinessChanged.
//   Unsubscribes in OnDispose() when window closes.
//
// =============================================================================

using System;
using UnityEngine;
using IronLegacy.Environment;
using IronLegacy.UI.IronOS.Views;

namespace IronLegacy.UI.IronOS.Presenters
{
    /// <summary>
    /// Concrete Presenter driving the Workshop Telemetry floating window.
    /// Implements <see cref="IDisposable"/> via <see cref="BasePresenter"/>.
    /// </summary>
    public sealed class WorkshopAppPresenter : BasePresenter
    {
        private readonly WorkshopAppView _view;
        private const string k_LogTag = "[WorkshopAppPresenter]";

        public WorkshopAppPresenter(WorkshopAppView view)
        {
            _view = view;
        }

        public override void Initialize()
        {
            base.Initialize();

            if (WorkshopManager.Instance != null)
            {
                _view.UpdateCleanliness(
                    WorkshopManager.Instance.CleanlinessScore,
                    WorkshopManager.Instance.TargetCleanliness,
                    WorkshopManager.Instance.IsWorkshopClean);

                // LAW 4: subscribe in Initialize
                WorkshopManager.Instance.OnCleanlinessChanged += HandleCleanlinessChanged;
            }
            else
            {
                Debug.LogWarning($"{k_LogTag} WorkshopManager.Instance is null — displaying default clean state.");
                _view.UpdateCleanliness(100, 100, true);
            }

            Debug.Log($"{k_LogTag} Initialized successfully.");
        }

        protected override void OnDispose()
        {
            // LAW 4: mirror subscriptions in OnDispose
            if (WorkshopManager.Instance != null)
            {
                WorkshopManager.Instance.OnCleanlinessChanged -= HandleCleanlinessChanged;
            }

            Debug.Log($"{k_LogTag} Disposed — WorkshopManager subscriptions removed.");
        }

        private void HandleCleanlinessChanged(int score)
        {
            if (WorkshopManager.Instance != null)
            {
                _view.UpdateCleanliness(
                    score,
                    WorkshopManager.Instance.TargetCleanliness,
                    WorkshopManager.Instance.IsWorkshopClean);
            }
        }
    }
}
