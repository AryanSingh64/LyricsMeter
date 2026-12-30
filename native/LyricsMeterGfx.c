/*
 * LyricsMeterGfx — Native C graphics, optical Liquid Glass shader,
 * hover glint, alpha-fade, and animation/transition math library.
 *
 * Pure C with zero C++ runtime dependencies.
 * Built with: clang -shared -O3 -msse2 -Wall -Wextra -o bin/LyricsMeterGfx.dll native/LyricsMeterGfx.c -lm
 */

#include <stdint.h>
#include <math.h>
#include <string.h>

#ifdef _WIN32
#define GFX_API __declspec(dllexport)
#else
#define GFX_API
#endif

static inline float clamp01f(float v) {
    return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v);
}

static inline float clamp255f(float v) {
    return v < 0.0f ? 0.0f : (v > 255.0f ? 255.0f : v);
}

static inline void sample_bilinear(
    const uint8_t* data, int w, int h, int stride,
    float fx, float fy, float* out_r, float* out_g, float* out_b)
{
    if (fx < 0.0f) fx = 0.0f;
    else if (fx > (float)w - 1.001f) fx = (float)w - 1.001f;
    if (fy < 0.0f) fy = 0.0f;
    else if (fy > (float)h - 1.001f) fy = (float)h - 1.001f;

    int x0 = (int)fx;
    int y0 = (int)fy;
    int x1 = (x0 + 1 < w) ? (x0 + 1) : x0;
    int y1 = (y0 + 1 < h) ? (y0 + 1) : y0;
    float tx = fx - (float)x0;
    float ty = fy - (float)y0;
    float w00 = (1.0f - tx) * (1.0f - ty);
    float w10 = tx * (1.0f - ty);
    float w01 = (1.0f - tx) * ty;
    float w11 = tx * ty;

    const uint8_t* p00 = data + y0 * stride + x0 * 4;
    const uint8_t* p10 = data + y0 * stride + x1 * 4;
    const uint8_t* p01 = data + y1 * stride + x0 * 4;
    const uint8_t* p11 = data + y1 * stride + x1 * 4;

    *out_b = (float)p00[0] * w00 + (float)p10[0] * w10 + (float)p01[0] * w01 + (float)p11[0] * w11;
    *out_g = (float)p00[1] * w00 + (float)p10[1] * w10 + (float)p01[1] * w01 + (float)p11[1] * w11;
    *out_r = (float)p00[2] * w00 + (float)p10[2] * w10 + (float)p01[2] * w01 + (float)p11[2] * w11;
}

GFX_API int32_t gfx_abi_version(void) {
    return 1;
}

/*
 * Separable fast box blur (two horizontal/vertical passes approximate a silky
 * Gaussian polish while staying ultra-clear and zero-GDI-allocation).
 */
GFX_API void gfx_box_blur_bgra(
    const uint8_t* src, int w, int h, int src_stride,
    uint8_t* tmp, uint8_t* dst, int dst_stride, int radius)
{
    if (!src || !tmp || !dst || w < 2 || h < 2) return;
    if (radius < 1) {
        int row_bytes = w * 4;
        for (int y = 0; y < h; y++) {
            memcpy(dst + y * dst_stride, src + y * src_stride, (size_t)row_bytes);
        }
        return;
    }
    if (radius > 16) radius = 16;

    const float inv = 1.0f / (float)(radius * 2 + 1);
    const int tmp_stride = w * 4;

    /* Horizontal pass: src -> tmp */
    for (int y = 0; y < h; y++) {
        const uint8_t* srow = src + y * src_stride;
        uint8_t* trow = tmp + y * tmp_stride;
        int sum_b = 0, sum_g = 0, sum_r = 0, sum_a = 0;
        for (int k = -radius; k <= radius; k++) {
            int cx = k < 0 ? 0 : (k >= w ? w - 1 : k);
            const uint8_t* p = srow + cx * 4;
            sum_b += p[0]; sum_g += p[1]; sum_r += p[2]; sum_a += p[3];
        }
        for (int x = 0; x < w; x++) {
            uint8_t* dp = trow + x * 4;
            dp[0] = (uint8_t)(sum_b * inv + 0.5f);
            dp[1] = (uint8_t)(sum_g * inv + 0.5f);
            dp[2] = (uint8_t)(sum_r * inv + 0.5f);
            dp[3] = (uint8_t)(sum_a * inv + 0.5f);

            int rem_x = x - radius;
            int add_x = x + radius + 1;
            if (rem_x < 0) rem_x = 0;
            if (add_x >= w) add_x = w - 1;
            const uint8_t* pr = srow + rem_x * 4;
            const uint8_t* pa = srow + add_x * 4;
            sum_b += (int)pa[0] - (int)pr[0];
            sum_g += (int)pa[1] - (int)pr[1];
            sum_r += (int)pa[2] - (int)pr[2];
            sum_a += (int)pa[3] - (int)pr[3];
        }
    }

    /* Vertical pass: tmp -> dst */
    for (int x = 0; x < w; x++) {
        int sum_b = 0, sum_g = 0, sum_r = 0, sum_a = 0;
        for (int k = -radius; k <= radius; k++) {
            int cy = k < 0 ? 0 : (k >= h ? h - 1 : k);
            const uint8_t* p = tmp + cy * tmp_stride + x * 4;
            sum_b += p[0]; sum_g += p[1]; sum_r += p[2]; sum_a += p[3];
        }
        for (int y = 0; y < h; y++) {
            uint8_t* dp = dst + y * dst_stride + x * 4;
            dp[0] = (uint8_t)(sum_b * inv + 0.5f);
            dp[1] = (uint8_t)(sum_g * inv + 0.5f);
            dp[2] = (uint8_t)(sum_r * inv + 0.5f);
            dp[3] = (uint8_t)(sum_a * inv + 0.5f);

            int rem_y = y - radius;
            int add_y = y + radius + 1;
            if (rem_y < 0) rem_y = 0;
            if (add_y >= h) add_y = h - 1;
            const uint8_t* pr = tmp + rem_y * tmp_stride + x * 4;
            const uint8_t* pa = tmp + add_y * tmp_stride + x * 4;
            sum_b += (int)pa[0] - (int)pr[0];
            sum_g += (int)pa[1] - (int)pr[1];
            sum_r += (int)pa[2] - (int)pr[2];
            sum_a += (int)pa[3] - (int)pr[3];
        }
    }
}

/*
 * Native optical Apple Liquid Glass renderer (Snell's-law bevel refraction,
 * chromatic dispersion, adaptive luminance glaze, Fresnel specular rim,
 * caustic ring, crisp outer lip). Writes premultiplied BGRA directly to dst.
 */
GFX_API void gfx_render_liquid_glass_lens(
    uint8_t* dst, int dst_w, int dst_h, int dst_stride,
    const uint8_t* src, int src_w, int src_h, int src_stride,
    float bx, float by, float bw, float bh,
    float radius, int light, float scale)
{
    if (!dst || !src || dst_w < 4 || dst_h < 4 || src_w < 2 || src_h < 2) return;

    const float s = scale < 0.75f ? 0.75f : scale;
    float r = radius < 2.0f ? 2.0f : radius;
    const float max_r = (bw < bh ? bw : bh) * 0.5f;
    if (r > max_r) r = max_r;

    const float half_w = bw * 0.5f;
    const float half_h = bh * 0.5f;
    const float cx = bx + half_w;
    const float cy = by + half_h;
    float bevel = 26.0f * s;
    const float max_bevel = (half_w < half_h ? half_w : half_h) * 0.56f;
    if (bevel > max_bevel) bevel = max_bevel;
    if (bevel < 14.0f) bevel = 14.0f;

    const float refract_px = (34.0f * s < 14.0f) ? 14.0f : (34.0f * s);
    const float disp_px = (5.2f * s < 1.8f) ? 1.8f : (5.2f * s);

    /* Sample average backdrop luminance for minimal adaptive dimming glaze */
    long lsum = 0;
    int ln = 0;
    int step_y = src_h / 16; if (step_y < 1) step_y = 1;
    int step_x = src_w / 16; if (step_x < 1) step_x = 1;
    for (int sy = 0; sy < src_h; sy += step_y) {
        const uint8_t* row = src + sy * src_stride;
        for (int sx = 0; sx < src_w; sx += step_x) {
            const uint8_t* p = row + sx * 4;
            lsum += (p[2] * 21 + p[1] * 72 + p[0] * 7) / 100;
            ln++;
        }
    }
    const float avg_luma = ln > 0 ? ((float)lsum / (float)ln) / 255.0f : 0.25f;

    const float tint_alpha = light
        ? (avg_luma < 0.45f ? 0.28f : 0.16f)
        : (avg_luma > 0.65f ? 0.34f : (avg_luma > 0.42f ? 0.22f : 0.14f));
    const float tr = light ? 250.0f : 14.0f;
    const float tg = light ? 252.0f : 20.0f;
    const float tb = light ? 255.0f : 34.0f;
    const float sat_boost = 1.62f;

    const float lx = -0.68f, ly = -0.73f;
    const float lx2 = 0.70f, ly2 = 0.71f;

    int x0 = (int)floorf(bx - 1.0f); if (x0 < 0) x0 = 0;
    int y0 = (int)floorf(by - 1.0f); if (y0 < 0) y0 = 0;
    int x1 = (int)ceilf(bx + bw + 1.0f); if (x1 >= dst_w) x1 = dst_w - 1;
    int y1 = (int)ceilf(by + bh + 1.0f); if (y1 >= dst_h) y1 = dst_h - 1;

    const float inv_inner_w = 1.0f / (half_w > 1.0f ? half_w : 1.0f);
    const float inv_inner_h = 1.0f / (half_h > 1.0f ? half_h : 1.0f);
    const float src_scale_x = (float)src_w / (float)dst_w;
    const float src_scale_y = (float)src_h / (float)dst_h;
    const float inv_bh = 1.0f / (bh > 1.0f ? bh : 1.0f);
    const float inv_dome_h = 1.0f / (bh * 0.55f > 1.0f ? bh * 0.55f : 1.0f);
    const float inv_bevel = 1.0f / bevel;
    const float lip_w = 1.35f * s;
    const float inv_lip = 1.0f / lip_w;
    const float sheen_k = light ? 0.14f : 0.065f;
    const float mag_k = 3.2f * s;
    const float inv_caustic_w = 1.0f / 0.065f;

    for (int y = y0; y <= y1; y++) {
        const float py = ((float)y + 0.5f) - cy;
        const float ay = py < 0.0f ? -py : py;
        const float qy = ay - (half_h - r);
        const float dyy = qy > 0.0f ? qy : 0.0f;
        const float dome = clamp01f(1.0f - ((float)y - by) * inv_dome_h);
        const float sheen = dome * dome * sheen_k;
        const float py_tint = py * inv_bh * 0.06f;
        const float mag_y = (py * inv_inner_h) * mag_k;
        uint8_t* drow = dst + y * dst_stride;

        for (int x = x0; x <= x1; x++) {
            const float px = ((float)x + 0.5f) - cx;
            const float ax = px < 0.0f ? -px : px;
            const float qx = ax - (half_w - r);
            const float dxx = qx > 0.0f ? qx : 0.0f;

            const float out_dist = sqrtf(dxx * dxx + dyy * dyy);
            const float in_dist = (qx > qy ? qx : qy);
            const float sdf = out_dist + (in_dist < 0.0f ? in_dist : 0.0f) - r;
            if (sdf > 1.0f) continue;

            const float cov = sdf <= -0.5f ? 1.0f : clamp01f(0.5f - sdf * (1.0f / 1.5f));
            if (cov <= 0.004f) continue;

            const float depth = sdf < 0.0f ? -sdf : 0.0f;

            /* Fast interior path: skip refraction, dispersion, Fresnel, caustic, prism, and lip */
            if (depth >= bevel) {
                const float base_sx = ((float)x + 0.5f) * src_scale_x - (px * inv_inner_w) * mag_k;
                const float base_sy = ((float)y + 0.5f) * src_scale_y - mag_y;
                float rr, gg, bb;
                sample_bilinear(src, src_w, src_h, src_stride, base_sx, base_sy, &rr, &gg, &bb);

                const float lum = rr * 0.2126f + gg * 0.7152f + bb * 0.0722f;
                rr = lum + (rr - lum) * sat_boost;
                gg = lum + (gg - lum) * sat_boost;
                bb = lum + (bb - lum) * sat_boost;

                float local_tint = tint_alpha + py_tint;
                if (local_tint < 0.0f) local_tint = 0.0f;
                const float inv_tint = 1.0f - local_tint;
                rr = rr * inv_tint + tr * local_tint;
                gg = gg * inv_tint + tg * local_tint;
                bb = bb * inv_tint + tb * local_tint;

                rr += (255.0f - rr) * sheen;
                gg += (255.0f - gg) * sheen;
                bb += (255.0f - bb) * sheen;

                uint8_t* dp = drow + x * 4;
                dp[0] = (uint8_t)clamp255f(bb);
                dp[1] = (uint8_t)clamp255f(gg);
                dp[2] = (uint8_t)clamp255f(rr);
                dp[3] = 255;
                continue;
            }

            float gx, gy;
            if (qx > 0.0f && qy > 0.0f) {
                const float inv = out_dist > 1e-4f ? 1.0f / out_dist : 0.0f;
                gx = (px >= 0.0f ? dxx : -dxx) * inv;
                gy = (py >= 0.0f ? dyy : -dyy) * inv;
            } else if (qx > qy) {
                gx = px >= 0.0f ? 1.0f : -1.0f;
                gy = 0.0f;
            } else {
                gx = 0.0f;
                gy = py >= 0.0f ? 1.0f : -1.0f;
            }

            const float t = clamp01f(depth * inv_bevel);
            const float inv_t = 1.0f - t;
            const float inv_t2 = inv_t * inv_t;
            const float curve = inv_t2 * (1.2f + 0.8f * inv_t);

            const float mag_x = (px * inv_inner_w) * mag_k;
            const float base_sx = ((float)x + 0.5f) * src_scale_x - gx * refract_px * curve - mag_x;
            const float base_sy = ((float)y + 0.5f) * src_scale_y - gy * refract_px * curve - mag_y;

            const float d_mag = disp_px * inv_t2;
            float rr, gg, bb;
            if (d_mag > 0.12f) {
                float tr_, tg_, tb_;
                sample_bilinear(src, src_w, src_h, src_stride, base_sx - gx * d_mag, base_sy - gy * d_mag, &rr, &tg_, &tb_);
                sample_bilinear(src, src_w, src_h, src_stride, base_sx, base_sy, &tr_, &gg, &tb_);
                sample_bilinear(src, src_w, src_h, src_stride, base_sx + gx * d_mag, base_sy + gy * d_mag, &tr_, &tg_, &bb);
            } else {
                sample_bilinear(src, src_w, src_h, src_stride, base_sx, base_sy, &rr, &gg, &bb);
            }

            const float lum = rr * 0.2126f + gg * 0.7152f + bb * 0.0722f;
            rr = lum + (rr - lum) * sat_boost;
            gg = lum + (gg - lum) * sat_boost;
            bb = lum + (bb - lum) * sat_boost;

            float local_tint = tint_alpha + py_tint;
            if (local_tint < 0.0f) local_tint = 0.0f;
            const float inv_tint = 1.0f - local_tint;
            rr = rr * inv_tint + tr * local_tint;
            gg = gg * inv_tint + tg * local_tint;
            bb = bb * inv_tint + tb * local_tint;

            rr += (255.0f - rr) * sheen;
            gg += (255.0f - gg) * sheen;
            bb += (255.0f - bb) * sheen;

            const float fresnel = inv_t2 * inv_t2;
            const float ndl1_raw = gx * lx + gy * ly;
            const float ndl2_raw = gx * lx2 + gy * ly2;
            const float ndl1 = ndl1_raw > 0.0f ? ndl1_raw : 0.0f;
            const float ndl2 = ndl2_raw > 0.0f ? ndl2_raw : 0.0f;
            const float spec = fresnel * (0.11f + 0.64f * ndl1 * ndl1 * ndl1 + 0.34f * ndl2 * ndl2 * ndl2);
            float caustic = 0.0f;
            if (t < 0.34f) {
                const float cd = (t - 0.09f) * inv_caustic_w;
                caustic = expf(-cd * cd) * (0.07f + 0.18f * ndl1 + 0.07f * ndl2);
            }
            /* Subtle dual inner reflection ring for thick poured-crystal depth */
            if (t > 0.18f && t < 0.42f) {
                const float cd2 = (t - 0.28f) * (1.0f / 0.075f);
                caustic += expf(-cd2 * cd2) * (0.03f + 0.06f * ndl1);
            }
            float rim_bright = spec + caustic;
            if (rim_bright > 0.92f) rim_bright = 0.92f;

            const float prism = inv_t2 * inv_t * 0.26f;
            const float pr = 255.0f - (gy > 0.0f ? 0.0f : prism * 58.0f);
            const float pg = 255.0f - prism * 22.0f;
            const float pb = 255.0f - (gy < 0.0f ? 0.0f : prism * 18.0f);

            const float inv_rb = 1.0f - rim_bright;
            rr = rr * inv_rb + pr * rim_bright;
            gg = gg * inv_rb + pg * rim_bright;
            bb = bb * inv_rb + pb * rim_bright;

            if (depth < lip_w) {
                const float lip = (1.0f - depth * inv_lip) * (0.28f + 0.62f * ndl1 + 0.24f * ndl2);
                rr += (255.0f - rr) * lip;
                gg += (255.0f - gg) * lip;
                bb += (255.0f - bb) * lip;
            }

            uint8_t* dp = drow + x * 4;
            dp[0] = (uint8_t)(clamp255f(bb) * cov);
            dp[1] = (uint8_t)(clamp255f(gg) * cov);
            dp[2] = (uint8_t)(clamp255f(rr) * cov);
            dp[3] = (uint8_t)clamp255f(cov * 255.0f);
        }
    }
}

/*
 * Native theme-matched cursor-reactive FX + click/enter ripple wave + open bloom
 * across ALL 9 presets (zero GDI+ allocations, zero auto-drifting bars!).
 *
 * style = ThemePalette.Preset:
 *   0 Default (cool satin)         1 Liquid Glass (iridescent prism)
 *   2 Glyph (Braun LED red ping)   3 Nordic (glacier ice mist)
 *   4 Aurora (indigo/violet/cyan)  5 Cyber (neon cyan/magenta/yellow scan)
 *   6 Sunset (golden-hour flare)   7 Soft Knit (warm cashmere lamp)
 *   8 Custom (uses accent RGB packed in argb1/argb2)
 */
GFX_API void gfx_blend_theme_fx(
    uint8_t* dst, int dst_w, int dst_h, int dst_stride,
    float bx, float by, float bw, float bh,
    float radius,
    float cur_x, float cur_y, float hover_amt,
    float rip_x, float rip_y, float rip_t, float rip_amp,
    float open_bloom, float vel_x, float vel_y,
    float scale, int light, int style,
    uint32_t accent1_rgb, uint32_t accent2_rgb)
{
    const float st = clamp01f(hover_amt);
    const float ra = clamp01f(rip_amp);
    const float ob = clamp01f(open_bloom);
    if (!dst || (st <= 0.008f && ra <= 0.008f && ob <= 0.008f) || bw < 12.0f || bh < 12.0f) return;

    const float s = scale < 0.75f ? 0.75f : scale;
    float r = radius < 1.0f ? 1.0f : radius;
    const float max_r = (bw < bh ? bw : bh) * 0.5f;
    if (r > max_r) r = max_r;

    /* Per-theme signature palette & physics */
    float br = 255.0f, bg = 255.0f, bb = 255.0f; /* primary bloom RGB */
    float cr = 186.0f, cg = 232.0f, cb = 255.0f; /* inner core RGB */
    float or_ = 204.0f, og = 174.0f, ob_ = 255.0f; /* opposite bounce RGB */
    float rr_p = 255.0f, rg_p = 240.0f, rb_p = 255.0f; /* ripple crest RGB */
    float rr_t = 178.0f, rg_t = 228.0f, rb_t = 255.0f; /* ripple trail RGB */
    float white_base = 48.0f, core_base = 40.0f, bounce_base = 28.0f, rim_base = 204.0f;
    float rip_strength = 0.42f;
    float bloom_str = 0.075f;
    float rim_w = (2.2f * s < 1.5f) ? 1.5f : (2.2f * s);
    int cyber_scan = 0;

    switch (style) {
        case 0: /* Default: crisp cool satin glass */
            br = 255; bg = 255; bb = 255;
            cr = 158; cg = 202; cb = 255;
            or_ = 148; og = 178; ob_ = 232;
            rr_p = 232; rg_p = 244; rb_p = 255;
            rr_t = 132; rg_t = 182; rb_t = 248;
            white_base = 30.0f; core_base = 24.0f; bounce_base = 16.0f; rim_base = 136.0f;
            rip_strength = 0.28f; bloom_str = 0.045f;
            break;
        case 2: /* Glyph: Braun / TE pocket radio with crisp red LED ping */
            br = 255; bg = 255; bb = 255;
            cr = 255; cg = 82; cb = 68;
            or_ = 212; og = 216; ob_ = 226;
            rr_p = 255; rg_p = 74; rb_p = 56;
            rr_t = 255; rg_t = 196; rb_t = 188;
            white_base = 28.0f; core_base = 16.0f; bounce_base = 12.0f; rim_base = 135.0f;
            rip_strength = 0.34f; bloom_str = 0.032f;
            break;
        case 3: /* Nordic: serene frosted glacier ice mist */
            br = 238; bg = 248; bb = 255;
            cr = 164; cg = 218; cb = 242;
            or_ = 188; og = 208; ob_ = 234;
            rr_p = 222; rg_p = 244; rb_p = 255;
            rr_t = 144; rg_t = 196; rb_t = 228;
            white_base = 34.0f; core_base = 26.0f; bounce_base = 18.0f; rim_base = 145.0f;
            rip_strength = 0.28f; bloom_str = 0.05f;
            break;
        case 4: /* Aurora: lush indigo / violet / cyan vinyl sheen */
            br = 224; bg = 214; bb = 255;
            cr = 120; cg = 228; cb = 255;
            or_ = 178; og = 124; ob_ = 255;
            rr_p = 188; rg_p = 152; rb_p = 255;
            rr_t = 92; rg_t = 226; rb_t = 255;
            white_base = 38.0f; core_base = 34.0f; bounce_base = 30.0f; rim_base = 176.0f;
            rip_strength = 0.36f; bloom_str = 0.06f;
            break;
        case 5: /* Cyber: Edgerunners Y2K electric yellow / cyan / magenta */
            br = 252; bg = 238; bb = 28;
            cr = 56; cg = 240; cb = 255;
            or_ = 255; og = 58; ob_ = 168;
            rr_p = 252; rg_p = 242; rb_p = 44;
            rr_t = 255; rg_t = 48; rb_t = 168;
            white_base = 34.0f; core_base = 38.0f; bounce_base = 32.0f; rim_base = 210.0f;
            rip_strength = 0.44f; bloom_str = 0.055f;
            rim_w = (2.6f * s < 1.8f) ? 1.8f : (2.6f * s);
            cyber_scan = 1;
            break;
        case 6: /* Sunset: golden-hour anime Polaroid sun flare */
            br = 255; bg = 224; bb = 176;
            cr = 255; cg = 144; cb = 108;
            or_ = 255; og = 112; ob_ = 164;
            rr_p = 255; rg_p = 206; rb_p = 112;
            rr_t = 255; rg_t = 118; rb_t = 148;
            white_base = 40.0f; core_base = 32.0f; bounce_base = 26.0f; rim_base = 178.0f;
            rip_strength = 0.36f; bloom_str = 0.055f;
            break;
        case 7: /* Soft Knit: cozy warm cashmere lamp glow */
            br = 255; bg = 244; bb = 226;
            cr = 246; cg = 192; cb = 172;
            or_ = 224; og = 186; ob_ = 196;
            rr_p = 255; rg_p = 236; rb_p = 212;
            rr_t = 234; rg_t = 184; rb_t = 172;
            white_base = 32.0f; core_base = 22.0f; bounce_base = 18.0f; rim_base = 128.0f;
            rip_strength = 0.26f; bloom_str = 0.045f;
            break;
        case 8: /* Custom: user accent colors */
            br = 255; bg = 255; bb = 255;
            cr = (float)((accent1_rgb >> 16) & 0xFF);
            cg = (float)((accent1_rgb >> 8) & 0xFF);
            cb = (float)(accent1_rgb & 0xFF);
            or_ = (float)((accent2_rgb >> 16) & 0xFF);
            og = (float)((accent2_rgb >> 8) & 0xFF);
            ob_ = (float)(accent2_rgb & 0xFF);
            rr_p = cr; rg_p = cg; rb_p = cb;
            rr_t = or_; rg_t = og; rb_t = ob_;
            white_base = 36.0f; core_base = 32.0f; bounce_base = 26.0f; rim_base = 168.0f;
            rip_strength = 0.36f; bloom_str = 0.055f;
            break;
        default: /* 1: Liquid Glass */
            br = 255; bg = 255; bb = 255;
            cr = 168; cg = 230; cb = 255;
            or_ = 204; og = 174; ob_ = 255;
            rr_p = 255; rg_p = 238; rb_p = 255;
            rr_t = 184; rg_t = 232; rb_t = 255;
            white_base = light ? 58.0f : 48.0f;
            core_base = light ? 36.0f : 40.0f;
            bounce_base = 28.0f;
            rim_base = light ? 220.0f : 204.0f;
            rip_strength = 0.42f;
            bloom_str = light ? 0.10f : 0.075f;
            break;
    }

    const float half_w = bw * 0.5f;
    const float half_h = bh * 0.5f;
    const float mid_x = bx + half_w;
    const float mid_y = by + half_h;

    float cx = cur_x < bx ? bx : (cur_x > bx + bw ? bx + bw : cur_x);
    float cy = cur_y < by ? by : (cur_y > by + bh ? by + bh : cur_y);
    const float ox = bx + (bx + bw - cx);
    const float oy = by + (by + bh - cy);

    float spd = sqrtf(vel_x * vel_x + vel_y * vel_y);
    if (spd > 1.0f) spd = 1.0f;
    const float rx = ((bw * 0.34f > 48.0f * s) ? bw * 0.34f : 48.0f * s) * (1.0f + spd * 0.24f);
    const float ry = ((bh * 0.50f > 38.0f * s) ? bh * 0.50f : 38.0f * s) * (1.0f - spd * 0.08f);
    const float inv_rx = 1.0f / rx;
    const float inv_ry = 1.0f / ry;
    const float inv_crx = 1.0f / (rx * 0.52f);
    const float inv_cry = 1.0f / (ry * 0.52f);
    const float inv_brx = 1.0f / (bw * 0.28f);
    const float inv_bry = 1.0f / (bh * 0.40f);

    float ldx = cx - mid_x;
    float ldy = cy - mid_y;
    const float llen = sqrtf(ldx * ldx + ldy * ldy);
    if (llen > 1e-3f) { ldx /= llen; ldy /= llen; }
    else { ldx = -0.68f; ldy = -0.73f; }

    const float diag = sqrtf(bw * bw + bh * bh);
    const float rip_rad = rip_t * diag * 0.92f;
    const float rip_w = (cyber_scan ? 10.0f : 18.0f) * s + rip_t * (cyber_scan ? 14.0f : 28.0f) * s;
    const float rip_inv_w = 1.0f / rip_w;
    const float rip_fade = ra * (1.0f - rip_t) * (1.0f - rip_t);
    const float rip_min_r = rip_rad - rip_w;
    const float rip_max_r = rip_rad + rip_w;
    const float rip_min_r2 = rip_min_r > 0.0f ? rip_min_r * rip_min_r : 0.0f;
    const float rip_max_r2 = rip_max_r * rip_max_r;

    const float white_a = (white_base / 255.0f) * st;
    const float cyan_a  = (core_base / 255.0f) * st;
    const float lav_a   = (bounce_base / 255.0f) * st;
    const float rim_max = (rim_base / 255.0f) * st;
    const float bloom_rim = ((rim_base * 0.82f) / 255.0f) * ob;
    const float inv_rim_w = 1.0f / rim_w;
    const float bloom_sheen = bloom_str * ob;

    int x0 = (int)floorf(bx); if (x0 < 0) x0 = 0;
    int y0 = (int)floorf(by); if (y0 < 0) y0 = 0;
    int x1 = (int)ceilf(bx + bw); if (x1 >= dst_w) x1 = dst_w - 1;
    int y1 = (int)ceilf(by + bh); if (y1 >= dst_h) y1 = dst_h - 1;

    for (int y = y0; y <= y1; y++) {
        const float fy = (float)y + 0.5f;
        const float py = fy - mid_y;
        const float ay = py < 0.0f ? -py : py;
        const float qy = ay - (half_h - r);
        const float dyy = qy > 0.0f ? qy : 0.0f;
        const float dy1 = (fy - cy) * inv_ry;
        const float dyc = (fy - cy) * inv_cry;
        const float dyb = (fy - oy) * inv_bry;
        const float dy1_2 = dy1 * dy1;
        const float dyc_2 = dyc * dyc;
        const float dyb_2 = dyb * dyb;
        const float rdy = fy - rip_y;
        const float rdy2 = rdy * rdy;
        /* Cyber theme subtle horizontal scanline modulation on glow only */
        const float scan = cyber_scan ? ((y & 2) ? 0.58f : 1.08f) : 1.0f;
        uint8_t* drow = dst + y * dst_stride;

        for (int x = x0; x <= x1; x++) {
            const float fx = (float)x + 0.5f;
            const float px = fx - mid_x;
            const float ax = px < 0.0f ? -px : px;
            const float qx = ax - (half_w - r);
            const float dxx = qx > 0.0f ? qx : 0.0f;

            const float out_dist = sqrtf(dxx * dxx + dyy * dyy);
            const float in_dist = (qx > qy ? qx : qy);
            const float sdf = out_dist + (in_dist < 0.0f ? in_dist : 0.0f) - r;
            if (sdf > 0.5f) continue;

            uint8_t* dp = drow + x * 4;
            const float da = (float)dp[3] * (1.0f / 255.0f);
            if (da <= 0.01f) continue;

            float dr = (float)dp[2];
            float dg = (float)dp[1];
            float db = (float)dp[0];

            if (bloom_sheen > 0.002f) {
                const float bs = bloom_sheen * scan;
                const float invb = 1.0f - bs;
                dr = dr * invb + cr * da * bs;
                dg = dg * invb + cg * da * bs;
                db = db * invb + cb * da * bs;
            }

            if (st > 0.008f) {
                const float dx1 = (fx - cx) * inv_rx;
                const float d1_2 = dx1 * dx1 + dy1_2;
                if (d1_2 < 1.0f) {
                    const float f = 1.0f - sqrtf(d1_2);
                    const float a = white_a * f * f * scan;
                    const float inv = 1.0f - a;
                    dr = dr * inv + br * da * a;
                    dg = dg * inv + bg * da * a;
                    db = db * inv + bb * da * a;

                    const float dxc = (fx - cx) * inv_crx;
                    const float dc_2 = dxc * dxc + dyc_2;
                    if (dc_2 < 1.0f) {
                        const float fc = 1.0f - sqrtf(dc_2);
                        const float ac = cyan_a * fc * fc * scan;
                        const float invc = 1.0f - ac;
                        dr = dr * invc + cr * da * ac;
                        dg = dg * invc + cg * da * ac;
                        db = db * invc + cb * da * ac;
                    }
                }

                const float dxb = (fx - ox) * inv_brx;
                const float db_2 = dxb * dxb + dyb_2;
                if (db_2 < 1.0f) {
                    const float f = 1.0f - sqrtf(db_2);
                    const float a = lav_a * f * f * scan;
                    const float inv = 1.0f - a;
                    dr = dr * inv + or_ * da * a;
                    dg = dg * inv + og * da * a;
                    db = db * inv + ob_ * da * a;
                }
            }

            if (rip_fade > 0.004f) {
                const float rdx = fx - rip_x;
                const float dist2 = rdx * rdx + rdy2;
                if (dist2 >= rip_min_r2 && dist2 <= rip_max_r2) {
                    const float dist = sqrtf(dist2);
                    const float delta = (dist - rip_rad) * rip_inv_w;
                    const float ring = (1.0f - delta * delta);
                    if (ring > 0.0f) {
                        const float a = rip_fade * ring * ring * rip_strength * scan;
                        const float inv = 1.0f - a;
                        const float pr = delta > 0.0f ? rr_p : rr_t;
                        const float pg = delta > 0.0f ? rg_p : rg_t;
                        const float pb = delta > 0.0f ? rb_p : rb_t;
                        dr = dr * inv + pr * da * a;
                        dg = dg * inv + pg * da * a;
                        db = db * inv + pb * da * a;
                    }
                }
            }

            const float abs_sdf = sdf < 0.0f ? -sdf : sdf;
            if (abs_sdf < rim_w) {
                const float edge = 1.0f - abs_sdf * inv_rim_w;
                float a_rim = bloom_rim * edge * edge;
                float rr_c = cr, rg_c = cg, rb_c = cb;
                if (st > 0.008f) {
                    float gx, gy;
                    if (qx > 0.0f && qy > 0.0f) {
                        const float inv = out_dist > 1e-4f ? 1.0f / out_dist : 0.0f;
                        gx = (px >= 0.0f ? dxx : -dxx) * inv;
                        gy = (py >= 0.0f ? dyy : -dyy) * inv;
                    } else if (qx > qy) {
                        gx = px >= 0.0f ? 1.0f : -1.0f;
                        gy = 0.0f;
                    } else {
                        gx = 0.0f;
                        gy = py >= 0.0f ? 1.0f : -1.0f;
                    }
                    const float align = gx * ldx + gy * ldy;
                    if (align > 0.0f) {
                        float ca = rim_max * edge * (0.15f + 0.85f * align * align);
                        if (ca > a_rim) {
                            a_rim = ca;
                            const float p = 1.0f - align;
                            rr_c = br * (1.0f - p) + cr * p;
                            rg_c = bg * (1.0f - p) + cg * p;
                            rb_c = bb * (1.0f - p) + cb * p;
                        }
                    } else if (align < -0.25f) {
                        float opp = (-align - 0.25f) * 1.333f;
                        float ca = rim_max * 0.44f * edge * opp * opp;
                        if (ca > a_rim) {
                            a_rim = ca;
                            rr_c = or_; rg_c = og; rb_c = ob_;
                        }
                    }
                }
                if (a_rim > 0.004f) {
                    if (a_rim > 0.92f) a_rim = 0.92f;
                    const float inv = 1.0f - a_rim;
                    dr = dr * inv + rr_c * da * a_rim;
                    dg = dg * inv + rg_c * da * a_rim;
                    db = db * inv + rb_c * da * a_rim;
                }
            }

            dp[0] = (uint8_t)clamp255f(db);
            dp[1] = (uint8_t)clamp255f(dg);
            dp[2] = (uint8_t)clamp255f(dr);
        }
    }
}

GFX_API void gfx_blend_liquid_fx(
    uint8_t* dst, int dst_w, int dst_h, int dst_stride,
    float bx, float by, float bw, float bh,
    float radius,
    float cur_x, float cur_y, float hover_amt,
    float rip_x, float rip_y, float rip_t, float rip_amp,
    float open_bloom, float vel_x, float vel_y,
    float scale, int light)
{
    gfx_blend_theme_fx(dst, dst_w, dst_h, dst_stride, bx, by, bw, bh, radius,
        cur_x, cur_y, hover_amt, rip_x, rip_y, rip_t, rip_amp, open_bloom, vel_x, vel_y,
        scale, light, 1, 0, 0);
}

GFX_API void gfx_blend_hover_glint(
    uint8_t* dst, int dst_w, int dst_h, int dst_stride,
    float bx, float by, float bw, float bh,
    float radius, float cur_x, float cur_y, float strength, float scale, int light)
{
    gfx_blend_liquid_fx(dst, dst_w, dst_h, dst_stride, bx, by, bw, bh, radius,
        cur_x, cur_y, strength, cur_x, cur_y, 1.0f, 0.0f, 0.0f, 0.0f, 0.0f, scale, light);
}

/* Native smoothstep bottom-edge artwork fade (premultiplied BGRA) */
GFX_API void gfx_fade_artwork_rows(uint8_t* data, int w, int h, int stride, int fade_rows) {
    if (!data || w < 1 || h < 1) return;
    if (fade_rows < 1) fade_rows = 1;
    if (fade_rows > h) fade_rows = h;
    const int first = h - fade_rows;
    const float denom = (float)(fade_rows > 1 ? fade_rows - 1 : 1);
    for (int y = first; y < h; y++) {
        const float t = (float)(y - first) / denom;
        const float opacity = 1.0f - t * t * (3.0f - 2.0f * t);
        uint8_t* row = data + y * stride;
        const int len = w * 4;
        for (int i = 0; i < len; i++) {
            row[i] = (uint8_t)(row[i] * opacity + 0.5f);
        }
    }
}

/* Native opaque-alpha fixup for GDI PrintWindow captures */
GFX_API void gfx_force_opaque_alpha(uint8_t* data, int w, int h, int stride) {
    if (!data || w < 1 || h < 1) return;
    for (int y = 0; y < h; y++) {
        uint8_t* row = data + y * stride;
        for (int x = 0; x < w; x++) {
            row[x * 4 + 3] = 255;
        }
    }
}

/* Native fast 20x12 region validator (zero allocations, zero P/Invoke loop) */
GFX_API void gfx_measure_region(
    const uint8_t* data, int w, int h, int stride,
    float* out_non_black, float* out_opaque)
{
    if (!data || w < 1 || h < 1) {
        if (out_non_black) *out_non_black = 0.0f;
        if (out_opaque) *out_opaque = 0.0f;
        return;
    }
    int step_x = w / 20; if (step_x < 1) step_x = 1;
    int step_y = h / 12; if (step_y < 1) step_y = 1;
    int total = 0, non_black = 0, opaque = 0;
    for (int y = 0; y < h; y += step_y) {
        const uint8_t* row = data + y * stride;
        for (int x = 0; x < w; x += step_x) {
            const uint8_t* p = row + x * 4;
            total++;
            if (p[3] >= 200) opaque++;
            if (p[2] > 2 || p[1] > 2 || p[0] > 2) non_black++;
        }
    }
    if (out_non_black) *out_non_black = total > 0 ? (float)non_black / (float)total : 0.0f;
    if (out_opaque) *out_opaque = total > 0 ? (float)opaque / (float)total : 0.0f;
}

/* Native deterministic micro-grain noise tile generator */
GFX_API void gfx_create_noise(uint8_t* data, int w, int h, int stride, int max_alpha, int r, int g, int b) {
    if (!data || w < 1 || h < 1 || max_alpha < 0) return;
    uint32_t state = (uint32_t)(9173 + max_alpha) * 2654435761u;
    const uint32_t mod = (uint32_t)(max_alpha + 1);
    for (int y = 0; y < h; y++) {
        uint8_t* row = data + y * stride;
        for (int x = 0; x < w; x++) {
            /* xorshift32: ultra-fast, crisp uniform grain */
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            uint8_t a = (uint8_t)(state % mod);
            uint8_t* p = row + x * 4;
            p[0] = (uint8_t)b;
            p[1] = (uint8_t)g;
            p[2] = (uint8_t)r;
            p[3] = a;
        }
    }
}

/* Native animation / transition easing & spring math */
GFX_API float gfx_ease_out_cubic(float t) {
    t = clamp01f(t);
    float inv = 1.0f - t;
    return 1.0f - inv * inv * inv;
}

GFX_API float gfx_spring_step(float current, float target, float dt_ms, float tau_ms, float snap_eps) {
    if (tau_ms < 1.0f) return target;
    float k = 1.0f - expf(-dt_ms / tau_ms);
    float next = current + (target - current) * k;
    float diff = target - next;
    if (diff < 0.0f) diff = -diff;
    return diff < snap_eps ? target : next;
}
