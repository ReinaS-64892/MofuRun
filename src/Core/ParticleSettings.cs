// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using V = Unilacrum.ComponentValue;
using F = Unilacrum.SnapshotField;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<ParticleSystem, (int Count, float Radius)> particleDefaults = new();

    // CopySerialized also copies native modules which the scripting model
    // doesn't inspect. Copy them by value and keep the destination's identity.
    internal override void CopyParticleSettings(ParticleSystem source, ParticleSystem target)
    {
        if (particleDefaults.TryGetValue(source, out var settingsBeforeEdit)) particleDefaults[target] = settingsBeforeEdit;
        static bool Setting(string key) => key is not ("m_GameObject" or "m_PrefabInstance" or
            "m_PrefabAsset" or "m_CorrespondingSourceObject" or "m_ObjectHideFlags");
        if (source.Source is { } src && target.Source is { } dst)
        {
            var settings = src.Properties.Entries.Where(e => Setting(e.Key.Scalar))
                .ToDictionary(e => e.Key.Scalar, e => e.Value);
            foreach (var key in dst.Properties.Entries.Select(e => e.Key.Scalar).Where(Setting).ToArray())
                if (!settings.ContainsKey(key)) dst.SetField(key, null);
            foreach (var (key, value) in settings) dst.SetField(key, value);
        }
        else if (snapshots.TryGetValue(source, out var origin) && snapshots.TryGetValue(target, out var copy))
        {
            var fields = copy.Data.Fields;
            for (int i = 0; i < fields.Count; i++)
                if (Setting(fields[i].Name))
                    fields[i] = origin.Data.Fields.Single(f => f.Name == fields[i].Name).Clone();
        }
        else if (source.Source != null || target.Source != null)
            throw new NotSupportedException("Particle copies require matching component representations.");
    }

    void TrackParticleSettings(ParticleSystem particles)
    {
        particleDefaults[particles] = (particles.main.maxParticles, particles.shape.radius);
        saveSdkChanges.Add(() =>
        {
            if (!particles) return;
            var (count, radius) = particleDefaults[particles];
            if (count != particles.main.maxParticles)
                Set(particles.main.maxParticles, "InitialModule", "maxNumParticles");
            if (radius != particles.shape.radius)
                Set(particles.shape.radius, "ShapeModule", "radius", "value");
            if (particles.emission.constantAssigned)
            {
                Set(0, "EmissionModule", "rateOverTime", "minMaxState");
                Set(particles.emission.rateOverTime, "EmissionModule", "rateOverTime", "scalar");
            }
        });

        void Set(object value, params string[] path)
        {
            if (particles.Source is { } raw)
            {
                V Replace(V current, int index)
                {
                    if (index == path.Length) return V.Text(Convert.ToString(value, Invariant));
                    var fields = current?.Entries.ToDictionary(e => e.Key.Scalar, e => e.Value) ?? new();
                    var key = path[index];
                    fields[key] = Replace(fields.GetValueOrDefault(key), index + 1);
                    return V.Mapping(fields.Select(p => (p.Key, p.Value)).ToArray());
                }
                raw.SetField(path[0], Replace(Field(raw.Properties, path[0]), 1));
                return;
            }
            if (!snapshots.TryGetValue(particles, out var snapshot))
                throw new InvalidDataException("Missing particle settings.");
            var children = snapshot.Data.Fields;
            foreach (var key in path[..^1]) children = children.Single(f => f.Name == key).Children;
            var last = children.Single(f => f.Name == path[^1]);
            children[children.IndexOf(last)] = F.Scalar(last.Name, last.TypeName, value).Data;
        }
    }
}
