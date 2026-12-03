// =============================================================================
// SplineBaker.cs
// Namespace : IronLegacy.Simulation
// Package   : Iron Legacy: Industrial Rise
// Phase     : 2.6 — Spline Baking, BRG Initialization, and GPU Resident Drawer
// =============================================================================
//
// PURPOSE
// -------
// SplineBaker pre-computes two NativeArray look-up tables (LUTs) from a Unity
// SplineContainer at scene-load time (or in an Editor build step). These LUTs
// are consumed every frame by ConveyorTranslationJob (Phase 2.5) to map a
// belt item's 1D scalar distance to a 3D world position + orientation without
// ever calling SplineUtility at runtime.
//
// WHY ARC-LENGTH PARAMETERIZATION?
// ---------------------------------
// A Unity Spline is natively parameterized by a "t" value in [0,1] that
// advances UNIFORMLY in CURVE PARAMETER SPACE, not in ARC-LENGTH (i.e., actual
// distance travelled along the curve). Because cubic Bezier and Catmull-Rom
// segments have varying curvature, equal steps in t produce UNEQUAL steps in
// distance. This causes items to appear to speed up on straight sections and
// slow down around bends — a physically incorrect and visually distracting
// artifact for a factory game where constant-velocity conveyors are expected.
//
// ARC-LENGTH PARAMETERIZATION fixes this by:
//   1. Querying the TOTAL arc length of the spline once.
//   2. Dividing it into N equal-distance steps (the "resolution").
//   3. For each step distance d, calling SplineUtility.ConvertIndexUnit(d,
//      PathIndexUnit.Distance, PathIndexUnit.Normalized) to obtain the
//      physically-correct t value that corresponds to that actual distance.
//   4. Evaluating SplineUtility.Evaluate(spline, t, ...) at that corrected t.
//
// The result: items sample the LUT at a linear rate and appear to move at a
// perfectly constant velocity regardless of spline curvature.
//
// HEMISPHERE ALIGNMENT (DOT-PRODUCT GUARD)
// -----------------------------------------
// Quaternions have a mathematical double-cover of 3D rotations: q and -q
// represent the SAME physical orientation. This causes a problem with nlerp
// (and lerp): if two consecutive LUT quaternions happen to be on OPPOSITE sides
// of the 4D unit hyper-sphere (their 4D dot product < 0), linear blending
// interpolates "the long way around" — a 360-degree visual flip rather than the
// intended short-arc rotation. slerp handles this via clamping, but we use nlerp
// for SIMD performance (see ConveyorTranslationJob.cs comments).
//
// The fix is a single dot-product check at BAKE TIME:
//   if math.dot(currentQ, previousQ) < 0  →  negate currentQ
//
// Negating a quaternion does not change the rotation it represents; it simply
// moves it to the same hemisphere as its predecessor. All subsequent nlerp calls
// at runtime are therefore guaranteed to interpolate "the short way around".
//
// USAGE EXAMPLE (from scene initializer)
// ----------------------------------------
//   var container = GetComponent<SplineContainer>();
//   SplineBaker.BakeSplineArcLength(
//       container,
//       resolution : 256,
//       out NativeArray<float3>      positions,
//       out NativeArray<quaternion>  rotations,
//       Allocator.Persistent);
//
//   // Pass positions & rotations to ConveyorLogisticsSystem / BRGManager.
//   // Dispose when the scene unloads:
//   positions.Dispose();
//   rotations.Dispose();
//
// =============================================================================

using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

namespace IronLegacy.Simulation
{
    /// <summary>
    /// Static utility that converts a Unity <see cref="SplineContainer"/> into a pair
    /// of <see cref="NativeArray{T}"/> look-up tables (positions + rotations) that are
    /// uniformly sampled in arc-length space, ready for BRG/Burst consumption.
    /// </summary>
    public static class SplineBaker
    {
        // ─────────────────────────────────────────────────────────────────────
        // Public API
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Bakes a <see cref="SplineContainer"/> into two NativeArray LUTs sampled
        /// uniformly in arc-length space.
        /// </summary>
        /// <param name="container">
        ///   The Unity SplineContainer component attached to the conveyor belt GameObject.
        ///   Its first spline (index 0) is used for baking.
        /// </param>
        /// <param name="resolution">
        ///   Number of samples to bake into the LUT. Higher values increase fidelity
        ///   at the cost of memory. Recommended: 128–512 for typical conveyor lengths.
        ///   NOTE: Both output NativeArrays will have exactly <paramref name="resolution"/>
        ///   elements (indices 0 .. resolution-1).
        /// </param>
        /// <param name="outPositions">
        ///   Output: NativeArray of world-space positions, one per LUT slot.
        ///   Allocated with <paramref name="allocator"/>; caller is responsible for Dispose().
        /// </param>
        /// <param name="outRotations">
        ///   Output: NativeArray of world-space orientations, hemisphere-aligned so that
        ///   consecutive entries always have a positive 4D dot product.
        ///   Allocated with <paramref name="allocator"/>; caller is responsible for Dispose().
        /// </param>
        /// <param name="allocator">
        ///   Unity.Collections.Allocator for the output arrays.
        ///   Use <see cref="Allocator.Persistent"/> for scene-lifetime LUTs.
        /// </param>
        public static void BakeSplineArcLength(
            SplineContainer             container,
            int                         resolution,
            out NativeArray<float3>     outPositions,
            out NativeArray<quaternion> outRotations,
            Allocator                   allocator = Allocator.Persistent)
        {
            // ── Validate inputs ────────────────────────────────────────────
            if (container == null)
                throw new ArgumentNullException(nameof(container),
                    "[SplineBaker] SplineContainer must not be null.");

            if (resolution < 2)
                throw new ArgumentOutOfRangeException(nameof(resolution),
                    "[SplineBaker] Resolution must be >= 2 to define at least start and end samples.");

            // ── Grab the first spline from the container ───────────────────
            // SplineContainer can hold multiple splines; we always bake index 0.
            // For multi-segment conveyors, the caller should merge splines first
            // or call BakeSplineArcLength once per segment and concatenate.
            ISpline spline = container.Splines[0];

            // ── Step 1: Query total arc length ─────────────────────────────
            // SplineUtility.CalculateLength walks the spline using Gaussian quadrature
            // and returns the arc length in LOCAL space. We need world-space length
            // (since the SplineContainer may be scaled), so we pass the local-to-world
            // matrix and let Unity correct for non-uniform scale.
            //
            // The result is used to compute the equal-distance step between LUT entries.
            float4x4 localToWorld = (float4x4)container.transform.localToWorldMatrix;
            float totalLength = SplineUtility.CalculateLength(spline, localToWorld);

            if (totalLength <= 0f)
            {
                Debug.LogError("[SplineBaker] Spline has zero arc-length. Bake aborted.");
                outPositions = default;
                outRotations = default;
                return;
            }

            // ── Allocate output LUTs ───────────────────────────────────────
            // UninitializedMemory avoids a zeroing pass since every slot is written.
            outPositions = new NativeArray<float3>(resolution, allocator, NativeArrayOptions.UninitializedMemory);
            outRotations = new NativeArray<quaternion>(resolution, allocator, NativeArrayOptions.UninitializedMemory);

            // ── Step 2: Sample at equal arc-length intervals ───────────────
            // distanceStep: the world-space distance between consecutive LUT entries.
            // For N entries we use N-1 intervals so the last entry lands exactly at
            // the spline's end (distance == totalLength), avoiding any rounding drift.
            float distanceStep = totalLength / (resolution - 1);

            // Sentinel: the "previous" quaternion used for hemisphere alignment.
            // Initialised to identity so the very first sample is never negated
            // (identity is never in the opposite hemisphere from a valid orientation
            // produced by LookRotationSafe on a forward-facing tangent).
            quaternion previousRotation = quaternion.identity;

            for (int i = 0; i < resolution; i++)
            {
                // ── Constant-Velocity Rule ─────────────────────────────────
                // currentDistance: the actual world-space arc-length distance we
                // want this LUT slot to correspond to, ranging from 0 to totalLength.
                float currentDistance = i * distanceStep;

                // Clamp to [0, totalLength] to prevent floating-point overshoot on
                // the very last sample (i == resolution - 1).
                currentDistance = math.clamp(currentDistance, 0f, totalLength);

                // Convert arc-length distance → normalised spline parameter t ∈ [0,1].
                // PathIndexUnit.Distance tells Unity that currentDistance is measured
                // in world-space metres along the curve.
                // PathIndexUnit.Normalized is the [0,1] t-parameter expected by Evaluate.
                //
                // Internally Unity builds a sorted arc-length table and binary-searches
                // it on each call — O(log N) against the spline's own internal samples.
                // This cost is BAKE-TIME only; ConveyorTranslationJob never calls this.
                float t = SplineUtility.ConvertIndexUnit(
                    spline,
                    currentDistance,
                    PathIndexUnit.Distance,
                    PathIndexUnit.Normalized);

                // ── Evaluate spline at the arc-length-correct t ────────────
                // SplineUtility.Evaluate returns:
                //   localPosition : local-space float3 point on the curve.
                //   localTangent  : local-space float3 first derivative (unnormalised).
                //   localUpVector : local-space float3 up hint for tilt/bank.
                SplineUtility.Evaluate(spline, t,
                    out float3 localPosition,
                    out float3 localTangent,
                    out float3 localUpVector);

                // ── Transform from local to world space ────────────────────
                // Position: full affine transform (translation + rotation + scale).
                float3 worldPosition = math.transform(localToWorld, localPosition);

                // Direction vectors (tangent, up): only rotation + scale, no translation.
                // We normalise to remove scale residual — after normalisation the vectors
                // are pure unit-direction, which is what LookRotationSafe expects.
                float3 worldTangent = math.normalize(math.rotate(localToWorld, localTangent));
                float3 worldUp      = math.normalize(math.rotate(localToWorld, localUpVector));

                // Build world-space orientation from forward (tangent) and up vectors.
                // LookRotationSafe: if tangent == float3.zero or tangent == up (degenerate),
                // falls back to quaternion.identity rather than returning NaN, making it
                // safe to use in production even for poorly authored splines.
                quaternion currentRotation = quaternion.LookRotationSafe(worldTangent, worldUp);

                // ── Hemisphere Alignment (Dot-Product Guard) ───────────────
                // A quaternion q and its negation -q represent the IDENTICAL 3D rotation.
                // However, nlerp (linear blend then normalise) between q and -q will
                // interpolate via the LONG path (≈ 360° rotation) instead of the short
                // path (≈ 0°), producing a violent visual flip on the conveyor belt.
                //
                // DETECTION: If the 4D dot product of consecutive quaternions < 0, they
                // are in opposite hemispheres of the 4D unit sphere (S³).
                //
                // FIX: Negate currentRotation.value (4D vector flip). This moves it to
                // the SAME hemisphere as previousRotation. The 3D rotation is unchanged.
                //
                // WHY HERE AND NOT AT RUNTIME: Doing this at bake time costs nothing
                // per frame. The guarantee propagates: if slot[i] is hemisphere-aligned
                // with slot[i-1], and nlerp only operates between adjacent slots, the
                // entire LUT is safe for nlerp interpolation.
                if (math.dot(currentRotation, previousRotation) < 0f)
                {
                    currentRotation.value = -currentRotation.value;
                }

                // Write baked data to output LUTs.
                outPositions[i] = worldPosition;
                outRotations[i] = currentRotation;

                // Advance the hemisphere guard sentinel for the next iteration.
                previousRotation = currentRotation;
            }

            Debug.Log($"[SplineBaker] Bake complete: {resolution} samples, " +
                      $"total length = {totalLength:F3}m, " +
                      $"step = {distanceStep * 100f:F2}cm, " +
                      $"allocator = {allocator}.");
        }

        // ─────────────────────────────────────────────────────────────────────
        // Convenience overload — defaults to Allocator.Persistent
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Overload that defaults to <see cref="Allocator.Persistent"/> for scene-lifetime LUTs.
        /// </summary>
        public static void BakeSplineArcLength(
            SplineContainer             container,
            int                         resolution,
            out NativeArray<float3>     outPositions,
            out NativeArray<quaternion> outRotations)
        {
            BakeSplineArcLength(container, resolution,
                out outPositions, out outRotations,
                Allocator.Persistent);
        }
    }
}
