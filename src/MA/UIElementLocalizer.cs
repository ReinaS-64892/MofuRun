// SPDX-License-Identifier: AGPL-3.0-or-later
using nadena.dev.ndmf.localization;
using UnityEngine.UIElements;

namespace nadena.dev.modular_avatar.core.editor;

// Use NDMF's public localization entry point for the headless inspector.
internal sealed class UIElementLocalizer(Localizer localizer)
{
    internal void Localize(VisualElement element) => localizer.LocalizeUIElements(element);
}
