// SPDX-License-Identifier: AGPL-3.0-or-later
using Unilacrum;
using F=Unilacrum.SnapshotField;

namespace UnityEngine
{
    public partial class Object { internal ObjectSnapshot Origin; internal bool Imported; }
    public partial class AnimationCurve {internal F Track;}
}
