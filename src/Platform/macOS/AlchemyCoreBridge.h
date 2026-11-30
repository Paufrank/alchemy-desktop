#ifndef ALCHEMY_CORE_BRIDGE_H
#define ALCHEMY_CORE_BRIDGE_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

// Enum kinds for alchemy_get_enum_name()
#define ALCHEMY_ENUM_STYLE        0
#define ALCHEMY_ENUM_UPSCALE      1
#define ALCHEMY_ENUM_PACING       2
#define ALCHEMY_ENUM_OSC          3
#define ALCHEMY_ENUM_PACING_SHORT 4

// Exact 68-byte sequential layout matching AlchemyWallpaper.Core.AlchemySettingsC
typedef struct AlchemySettingsC {
    int32_t alchemy_style;          // 0=ClassicWmp, 1=PsychedelicFlow, 2=DeepTrance
    int32_t oscillation_mode;       // 0=Auto, 1=SystemOnly, 2=AmbientChill, 3=SynthPulse, 4=ElectricStorm, 5=HarmonicLissajous
    int32_t upscale_mode;           // 0=Nearest, 1=Bilinear, 2=Bicubic, 3=BicubicSharpen
    int32_t frame_pacing;           // 0=VSync, 1=VSyncHalf, 2=Fixed60, 3=Fixed30, 4=Fixed15
    int32_t render_scale_percent;   // 25..100
    float   sharpen_strength;       // 0.0..1.0
    float   brightness;             // 0.5..1.8
    float   contrast;               // 0.5..1.8
    float   saturation;             // 0.0..2.0
    float   glow_strength;          // 0.0..1.0
    float   audio_gain;             // 0.2..4.0
    float   smoothing;              // 0.0..0.95
    float   osc_speed;              // 0.2..3.0
    float   osc_energy;             // 0.2..1.5
    float   silence_timeout_sec;    // 0.5..10.0
    int32_t auto_pause_fullscreen;  // 0 or 1
    int32_t start_minimized;        // 0 or 1
} AlchemySettingsC;

// Exact 20-byte sequential layout matching AlchemyWallpaper.Core.AlchemyFrameInfoC
typedef struct AlchemyFrameInfoC {
    float   peak_l;                 // 0.0..1.0
    float   peak_r;                 // 0.0..1.0
    float   chromatic_pulse;        // 0.0..1.0 (always 0.0 in ClassicWmp)
    float   bass_bounce_zoom;       // 0.955..1.0
    int32_t is_live_audio_active;   // 0 or 1
} AlchemyFrameInfoC;

// Lifecycle
void*   alchemy_create(int32_t width, int32_t height);
void    alchemy_destroy(void* handle);

// Settings & Localization
void    alchemy_load_settings(void* handle, AlchemySettingsC* out_settings, char* lang_out, int32_t lang_cap);
void    alchemy_apply_settings(void* handle, const AlchemySettingsC* in_settings, const char* lang_utf8, int32_t save);
void    alchemy_reset_defaults(void* handle, AlchemySettingsC* out_settings, char* lang_out, int32_t lang_cap);
int32_t alchemy_get_l10n(const char* lang_utf8, const char* key_utf8, char* out_buf, int32_t buf_len);
int32_t alchemy_get_enum_name(const char* lang_utf8, int32_t enum_kind, int32_t enum_val, int32_t monitor_hz, char* out_buf, int32_t buf_len);
int32_t alchemy_get_settings_dir(char* out_buf, int32_t buf_len);

// Audio & Frame Rendering
void    alchemy_push_audio(void* handle, const float* left, const float* right, int32_t frames);
int32_t alchemy_render_frame(void* handle, void* bgra_ptr, int32_t width, int32_t height, AlchemyFrameInfoC* out_info);

// Effect / Preset Control
void    alchemy_next_effect(void* handle);
void    alchemy_select_preset(void* handle, int32_t index);
void    alchemy_set_deterministic(void* handle, int32_t enabled);
int32_t alchemy_get_effect_name(void* handle, char* utf8_buf, int32_t buf_len);
int32_t alchemy_get_preset_count(void);

#ifdef __cplusplus
}
#endif

#endif // ALCHEMY_CORE_BRIDGE_H
