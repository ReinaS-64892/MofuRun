// SPDX-License-Identifier: AGPL-3.0-or-later
#include <ImfChannelList.h>
#include <ImfFrameBuffer.h>
#include <ImfHeader.h>
#include <ImfInputFile.h>
#include <ImfPartType.h>
#include <cstdint>
#include <string>

#ifdef _WIN32
#define EXPORT __declspec(dllexport)
#else
#define EXPORT __attribute__((visibility("default")))
#endif

// Query and decode separately so the importer can check sizes before allocation.
// Use the data window, including a nonzero origin, and let OpenEXR handle tiles.
extern "C" EXPORT int mofu_read_exr(const char* path, int* width, int* height,
                                    int* bytes, unsigned char* dst, int capacity) noexcept
{
    try
    {
        Imf::InputFile file(path, 0);
        const auto& header = file.header();
        if (header.hasType() && Imf::isDeepData(header.type())) return 0;
        const auto& box = header.dataWindow();
        int64_t w = int64_t(box.max.x) - box.min.x + 1;
        int64_t h = int64_t(box.max.y) - box.min.y + 1;
        if (w <= 0 || h <= 0 || w > 67108864 || h > 67108864 || w*h > 67108864) return 0;
        const auto& channels = header.channels();
        std::string prefix;
        bool found = false;
        int size = 2;
        for (auto it = channels.begin(); it != channels.end(); ++it)
        {
            if (it.channel().type != Imf::HALF) size = 4;
            std::string name(it.name());
            auto start = name.rfind('.') + 1;
            if (start + 1 == name.size() && std::string("RGBYA").find(name[start]) != std::string::npos &&
                (!found || start == 0))
            {
                prefix = name.substr(0, start);
                found = true;
            }
        }
        if (!found) return 0;
        if (!dst)
        {
            *width = int(w);
            *height = int(h);
            *bytes = size;
            return 1;
        }
        if (*width != w || *height != h || *bytes != size || capacity != w*h*4*size) return 0;
        Imf::FrameBuffer buffer;
        bool gray = channels.findChannel(prefix+"Y") && !channels.findChannel(prefix+"R");
        for (int c = 0; c < 4; ++c)
        {
            if (gray && (c == 1 || c == 2)) continue;
            auto name = prefix + (gray && c == 0 ? 'Y' : "RGBA"[c]);
            buffer.insert(name, Imf::Slice::Make(size == 2 ? Imf::HALF : Imf::FLOAT,
                dst + c*size, box, 4*size, w*4*size, 1, 1, c == 3 ? 1.0 : 0.0));
        }
        file.setFrameBuffer(buffer);
        file.readPixels(box.min.y, box.max.y);
        if (gray)
            for (int i = 0; i < capacity; i += 4*size)
                for (int j = 0; j < size; ++j)
                    dst[i+size+j] = dst[i+2*size+j] = dst[i+j];
        return 1;
    }
    catch (...) { return 0; }
}
