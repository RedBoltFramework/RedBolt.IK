// Copyright (c) 2026 RedBolt and contributors.
// This work is licensed under the terms of the MIT license.
// For a copy, see <https://opensource.org/licenses/MIT> or the accompanying LICENSE file.

namespace RedBolt.IK;

using RedBolt.Math;

/// <summary><see cref="IKSettings"/> with the weights of the IK solver.</summary>
public struct IKSolverSettings
{
    public IKSettings Base = new();

    /// <summary>Global IK weight.</summary>
    public float Weight = 1.0f;

    // Per-component-type IK weight.
    public float WeightArm = 1.0f;
    public float WeightLeg = 1.0f;
    public float WeightLimb = 1.0f;
    public float WeightSpine = 1.0f;
    public float WeightHead = 1.0f;
    public float WeightChain = 1.0f;
    public float WeightIdentity = 1.0f;
    public float WeightRotateTo = 1.0f;

    public IKSolverSettings()
    {
    }
}
