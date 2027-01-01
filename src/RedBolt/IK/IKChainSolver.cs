// Copyright (c) 2026 RedBolt and contributors.
// This work is licensed under the terms of the MIT license.
// For a copy, see <https://opensource.org/licenses/MIT> or the accompanying LICENSE file.

namespace RedBolt.IK;

using System;

using RedBolt.Core;
using RedBolt.Graphics;
using RedBolt.Math;
using RedBolt.Scene;

[Reflected(ObjectCategory.Category_IK, InheritAttributes = false)]
public partial class IKChainSolver : IKSolverComponent
{

    public IKChainSolver()
    {
    }

    public override void Dispose()
    {
        base.Dispose();
    }


    public override void DrawDebugGeometry(DebugRenderer? debug, bool depthTest)
    {
        var segments = _chain.GetSegments();
        for (var i = 0; i < segments.Count; ++i)
        {
            var segment = segments[i];
            var isLastSegment = i == segments.Count - 1;
            DrawIKNode(debug!, segment.BeginNode!, isLastSegment);
            DrawIKSegment(debug!, segment.BeginNode!, segment.EndNode!);
            if (isLastSegment)
                DrawIKNode(debug!, segment.EndNode!, false);
        }

        if (_target is not null && _target.TryGetTarget(out var target))
            DrawIKTarget(debug!, target, false);
    }

    /// <summary>Attributes.</summary>
    public void SetBoneNames(StringVector names)
    {
        _boneNames = new StringVector(names);
        OnTreeDirty();
    }

    public StringVector GetBoneNames()
    {
        return _boneNames;
    }


    [Serialized("Target Name")]
    public string TargetName
    {
        get => _targetName;
        set { _targetName = value; OnTreeDirty(); }
    }

    /// <summary>Implement IKSolverComponent.</summary>
    protected override bool InitializeNodes(IKNodeCache nodeCache)
    {
        var target = AddCheckedNode(nodeCache, _targetName);
        _target = target is not null ? new WeakReference<Node>(target) : null;
        if (target is null)
            return false;

        if (_boneNames.Count < 2)
            return false;

        var chain = new IKFabrikChain();
        for (var i = 0; i < _boneNames.Count; ++i)
        {
            var bone = AddSolverNode(nodeCache, _boneNames[i]);
            if (bone is null)
                return false;

            chain.AddNode(bone);
        }

        _chain = chain;
        _localPositions = new Vector3f[chain.GetSegments().Count];
        return true;
    }

    protected override void UpdateChainLengths(Transform inverseLocalFrameOfReference)
    {
        _chain.UpdateLengths();
    }

    protected override void SolveInternal(Transform frameOfReference, IKSolverSettings settings, float timeStep)
    {
        var weight = MathDefs.Clamp(settings.Weight * settings.WeightChain, 0.0f, 1.0f);
        if (weight < MathDefs.LargeEpsilon)
            return;

        _target!.TryGetTarget(out var target);
        _chain.Solve(target!.WorldPosition, settings.Base);

        if (weight != 1.0f)
        {
            var segments = _chain.GetSegments();
            for (var i = 0; i < segments.Count; ++i)
            {
                var beginNode = segments[i].BeginNode!;
                _localPositions[i] = beginNode.Rotation.Inverse * (segments[i].EndNode!.Position - beginNode.Position);
            }

            foreach (var boneNode in _chain.GetNodes())
                boneNode.Rotation = boneNode.PreviousRotation.Slerp(boneNode.Rotation, weight);

            for (var i = 0; i < segments.Count; ++i)
            {
                var beginNode = segments[i].BeginNode!;
                segments[i].EndNode!.Position = beginNode.Position + beginNode.Rotation * _localPositions[i];
            }
        }
    }

    [Serialized("Bone Names", Setter = nameof(SetBoneNames))]
    private StringVector _boneNames = new StringVector();
    private string _targetName = string.Empty;

    private IKFabrikChain _chain = new();
    private Vector3f[] _localPositions = [];
    private WeakReference<Node>? _target;
}
