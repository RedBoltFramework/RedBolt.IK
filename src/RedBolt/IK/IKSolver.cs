// Copyright (c) 2026 RedBolt and contributors.
// This work is licensed under the terms of the MIT license.
// For a copy, see <https://opensource.org/licenses/MIT> or the accompanying LICENSE file.

namespace RedBolt.IK;

using System;
using System.Collections.Generic;

using RedBolt.Core;
using RedBolt.Graphics;
using RedBolt.Math;
using RedBolt.Scene;

[Reflected(ObjectCategory.Category_IK, InheritAttributes = false)]
public partial class IKSolver : LogicComponent, IInverseKinematicsSolver
{

    public IKSolver()
    {
        SetUpdateEventMask(UpdateEvent.UsePostUpdate | UpdateEvent.UseWorldOriginUpdate);
    }

    public override void Dispose()
    {
        base.Dispose();
    }

    // TODO: port
    // URHO3D_ACTION_STATIC_LABEL("Set as origin", MarkSolversDirty,
    //     "Set current pose as original one. AnimatedModel skeleton is used if present.");

    /// <summary>Notify host component that the list of solvers is dirty and needs to be rebuilt.</summary>
    public void MarkSolversDirty()
    {
        _solversDirty = true;
    }

    /// <summary>Solve the IK forcibly.</summary>
    public void Solve(float timeStep)
    {
        if (TryGetNode() is null)
            return;

        if (IsChainTreeExpired())
            _solversDirty = true;

        if (_solversDirty)
        {
            _solversDirty = false;
            _solvers.Clear();
            var solvers = Node.FindComponents<IKSolverComponent>(
                ComponentSearchFlag.SelfOrChildrenRecursiveDerived);
            for (var i = 0; i < solvers.Count; ++i)
                _solvers.Add(new WeakReference<IKSolverComponent>(solvers[i]));
            RebuildSolvers();
        }

        if (_solvers.Count == 0 || _solverNodes.Count == 0)
            return;

        SendIKEvent(true);

        if (_solveFromOriginal)
            UpdateOriginalTransforms();
        else
            SetOriginalTransforms();

        ValidateSettings();
        for (var i = 0; i < _solvers.Count; ++i)
        {
            if (_solvers[i].TryGetTarget(out var solver))
                solver.Solve(_settings, timeStep);
        }
        SendIKEvent(false);

        Node.GetComponent<AnimatedModel>()?.UpdateBoneBoundingBox();
    }

    /// <summary>Implement LogicComponent.</summary>
    public override void PostUpdate(float timeStep)
    {
        if (TryGetNode() is null)
            return;

        var scene = Scene!;

        // Cannot solve when paused if there's no AnimatedModel because it will disturb original pose.
        if (_solveWhenPaused && !Node.HasComponent<AnimatedModel>())
            _solveWhenPaused = false;

        if (scene.IsUpdateEnabled() || _solveWhenPaused)
            Solve(timeStep);
    }

    public override SceneUpdateEventType GetPostUpdateEvent()
    {
        return SceneUpdateEventType.Get<SceneEvents.SceneDrawableUpdateFinishedEvent>();
    }

    public override void UpdateWorldOrigin(IntVector3 oldOrigin, IntVector3 newOrigin, IntVector3 delta)
    {
        var entries = _solverNodes.Entries;
        for (var i = 0; i < entries.Count; ++i)
            entries[i].SolverNode.PreviousPosition -= delta.ToVector3();
        for (var i = 0; i < _solvers.Count; ++i)
        {
            if (_solvers[i].TryGetTarget(out var solver))
                solver.UpdateWorldOrigin(oldOrigin, newOrigin, delta);
        }
    }

    /// <summary>Attributes.</summary>
    [Serialized("Solve when Paused")]
    public bool SolveWhenPaused
    {
        get => _solveWhenPaused;
        set => _solveWhenPaused = value;
    }

    [Serialized("Solve from Original")]
    public bool SolveFromOriginal
    {
        get => _solveFromOriginal;
        set => _solveFromOriginal = value;
    }

    [Serialized("Continuous Rotation", DefaultSource = nameof(GetContinuousRotationDefault))]
    public bool ContinuousRotation
    {
        get => _settings.Base.ContinuousRotations;
        set => _settings.Base.ContinuousRotations = value;
    }

    [Serialized("Weight")]
    public float Weight
    {
        get => _settings.Weight;
        set => _settings.Weight = value;
    }

    [Serialized("Weight: Arm")]
    public float WeightArm
    {
        get => _settings.WeightArm;
        set => _settings.WeightArm = value;
    }

    [Serialized("Weight: Leg")]
    public float WeightLeg
    {
        get => _settings.WeightLeg;
        set => _settings.WeightLeg = value;
    }

    [Serialized("Weight: Limb")]
    public float WeightLimb
    {
        get => _settings.WeightLimb;
        set => _settings.WeightLimb = value;
    }

    [Serialized("Weight: Spine")]
    public float WeightSpine
    {
        get => _settings.WeightSpine;
        set => _settings.WeightSpine = value;
    }

    [Serialized("Weight: Head")]
    public float WeightHead
    {
        get => _settings.WeightHead;
        set => _settings.WeightHead = value;
    }

    [Serialized("Weight: Chain")]
    public float WeightChain
    {
        get => _settings.WeightChain;
        set => _settings.WeightChain = value;
    }

    [Serialized("Weight: Identity")]
    public float WeightIdentity
    {
        get => _settings.WeightIdentity;
        set => _settings.WeightIdentity = value;
    }

    [Serialized("Weight: Rotate To")]
    public float WeightRotateTo
    {
        get => _settings.WeightRotateTo;
        set => _settings.WeightRotateTo = value;
    }

    /// <summary>Find bone data by Node.</summary>
    public IKNode? GetNodeData(Node node)
    {
        return _solverNodes.Get(node);
    }

    protected override void OnNodeSet(Node? previousNode, Node? currentNode)
    {
        if (previousNode is not null)
            previousNode.GetComponent<IKSolver>()?.MarkSolversDirty();
        if (currentNode is not null)
            currentNode.GetComponent<IKSolver>()?.MarkSolversDirty();
    }

    private static bool GetEnabledDefault() => true;

    private static bool GetContinuousRotationDefault() => false;

    [Serialized("Is Enabled", DefaultSource = nameof(GetEnabledDefault), Setter = nameof(SetEnabled))]
    private bool GetEnabled() => Enabled;

    private bool IsChainTreeExpired()
    {
        if (_solvers.Count != 0 && _solverNodes.Count == 0)
            return true;

        var entries = _solverNodes.Entries;
        for (var i = 0; i < entries.Count; ++i)
        {
            if (!entries[i].Node.TryGetTarget(out _))
                return true;
        }
        return false;
    }

    private void RebuildSolvers()
    {
        _solverNodes.Clear();
        if (_solvers.Count == 0)
            return;

        var solverNodes = new IKNodeCache();
        for (var i = 0; i < _solvers.Count; ++i)
        {
            if (!_solvers[i].TryGetTarget(out var solver) || !solver.Initialize(solverNodes))
                return;
        }

        _solverNodes = solverNodes;

        // Reset skeleton on initialization to get true initial pose.
        var animationController = Node.GetComponent<AnimationController>();
        if (animationController is not null && animationController.IsSkeletonReset())
            GetComponent<AnimatedModel>()?.GetSkeleton().Reset();

        SetOriginalTransforms();

        for (var i = 0; i < _solvers.Count; ++i)
        {
            if (_solvers[i].TryGetTarget(out var solver))
                solver.NotifyPositionsReady();
        }
    }

    private void SetOriginalTransforms()
    {
        var worldTransform = Node.GetWorldTransform();
        var entries = _solverNodes.Entries;
        for (var i = 0; i < entries.Count; ++i)
        {
            var entry = entries[i];
            if (entry.Node.TryGetTarget(out var node))
            {
                var localTransform = IKSolverComponent.GetParentTransform(node, Node);
                entry.SolverNode.SetOriginalTransform(localTransform.Translation, localTransform.Rotation, worldTransform);
            }
        }
    }

    private void UpdateOriginalTransforms()
    {
        var worldTransform = Node.GetWorldTransform();
        var entries = _solverNodes.Entries;
        for (var i = 0; i < entries.Count; ++i)
            entries[i].SolverNode.UpdateOriginalTransform(worldTransform);
    }

    private void SendIKEvent(bool preSolve)
    {
        if (preSolve)
        {
            var eventData = new IKEvents.IKPreSolveEvent
            {
                Node = Node,
                IKSolver = this
            };
            Node.SendEvent(ref eventData);
        }
        else
        {
            var eventData = new IKEvents.IKPostSolveEvent
            {
                Node = Node,
                IKSolver = this
            };
            Node.SendEvent(ref eventData);
        }
    }

    private void ValidateSettings()
    {
        _settings.Weight = MathDefs.Clamp(_settings.Weight, 0.0f, 1.0f);
        _settings.WeightArm = MathDefs.Clamp(_settings.WeightArm, 0.0f, 1.0f);
        _settings.WeightLeg = MathDefs.Clamp(_settings.WeightLeg, 0.0f, 1.0f);
        _settings.WeightLimb = MathDefs.Clamp(_settings.WeightLimb, 0.0f, 1.0f);
        _settings.WeightSpine = MathDefs.Clamp(_settings.WeightSpine, 0.0f, 1.0f);
        _settings.WeightHead = MathDefs.Clamp(_settings.WeightHead, 0.0f, 1.0f);
        _settings.WeightChain = MathDefs.Clamp(_settings.WeightChain, 0.0f, 1.0f);
        _settings.WeightIdentity = MathDefs.Clamp(_settings.WeightIdentity, 0.0f, 1.0f);
        _settings.WeightRotateTo = MathDefs.Clamp(_settings.WeightRotateTo, 0.0f, 1.0f);
    }

    private bool _solveWhenPaused;
    private bool _solveFromOriginal = true;
    private IKSolverSettings _settings = new();

    private bool _solversDirty;

    private readonly List<WeakReference<IKSolverComponent>> _solvers = [];

    private IKNodeCache _solverNodes = new();
}
