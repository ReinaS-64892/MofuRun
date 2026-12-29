// SPDX-License-Identifier: AGPL-3.0-or-later
#include "ufbx.h"

// The Unilacrum loader owns the scene. Borrow only the encoded bytes for the
// texture ID returned by ul_texture_transforms, up to the matching ul_free.
__attribute__((visibility("default")))
const void *mofu_texture_content(const ufbx_scene *scene, int index, size_t *length)
{
    if (!scene || !length || index < 0 || (size_t)index >= scene->textures.count)
        return NULL;
    ufbx_blob content = scene->textures.data[index]->content;
    *length = content.size;
    return content.data;
}
