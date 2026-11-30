import AppKit
import CoreGraphics
import Foundation
import SwiftUI

// MARK: - Host Controller Protocol

/// Contract implemented by main.swift to wire the native macOS Metal desktop host,
/// CoreAudio process tap, NativeAOT AlchemyCore engine, and Menu Bar status item.
/// All methods are invoked on the main thread.
public protocol MacWallpaperController: AnyObject {
    func applySettings(_ settings: AlchemySettingsC, language: String, save: Bool)
    func togglePause()
    func nextEffect()
    func togglePreviewWindow()
    func resetDefaults()
    func setAutostart(_ enabled: Bool)
    func openSettingsFolder()
    func requestAudioPermission()
    func hideToMenuBar()
    func requestExit()
}

// MARK: - C ABI Localization Bridge Helpers

public enum MacL10n {
    public static func isRu(_ lang: String) -> Bool {
        return lang.lowercased() == "ru"
    }

    /// Reads localized string from AlchemyCore C ABI, adapting 4 Windows-specific strings for macOS UX.
    public static func get(_ lang: String, _ key: String) -> String {
        let ru = isRu(lang)
        switch key {
        case "status.audio_live":
            return ru ? "Звук Mac" : "Mac Audio"
        case "chk.autostart":
            return ru ? "Автозапуск при входе в macOS (в строке меню)" : "Launch at Login (minimized to menu bar)"
        case "chk.start_minimized":
            return ru ? "Всегда запускать свернутым в строку меню" : "Always start minimized to menu bar"
        case "footer.hint":
            return ru ? "Закрытие сворачивает в строку меню · by yar_ep" : "Closing minimizes to menu bar · by yar_ep"
        case "btn.hide_tray":
            return ru ? "В меню" : "Hide"
        case "btn.minimize_tray_tip":
            return ru ? "Свернуть в строку меню" : "Minimize to menu bar"
        case "btn.close_tray_tip":
            return ru ? "Скрыть в строку меню" : "Hide to menu bar"
        case "tray.autostart":
            return ru ? "Автозапуск при входе" : "Launch at Login"
        case "about.desc":
            return ru
                ? "100% открытый C#-движок Alchemy (NativeAOT + Metal): трибьют WMP Alchemy с GPU-апскейлом, VSync и живым откликом на звук Mac."
                : "100% open-source pure C# Alchemy engine (NativeAOT + Metal): nostalgic WMP tribute with Metal GPU upscaling, VSync & Mac system audio."
        case "about.credits":
            return ru
                ? "Оригинал: Microsoft & Averett (WMP) · Справка WMP Legacy Visualizers: Ryan Circelli (MIT) · Движок Alchemy, Metal-шейдер и Aero UI: yar_ep (MIT)."
                : "Original Alchemy: Microsoft & Averett (WMP) · WMP Legacy Visualizers reference: Ryan Circelli (MIT) · Alchemy engine, Metal shader & Aero UI: yar_ep (MIT)."
        case "mac.audio_perm_title":
            return ru ? "Доступ к системному звуку" : "System Audio Capture"
        case "mac.audio_perm_grant":
            return ru ? "Разрешить звук" : "Enable Audio"
        case "mac.audio_perm_hint":
            return ru ? "Разрешите захват аудио для реакции на музыку" : "Allow audio tap to react to Mac playback"
        default:
            break
        }

        var buf = [CChar](repeating: 0, count: 512)
        let written = alchemy_get_l10n(lang, key, &buf, Int32(buf.count))
        if written > 0 {
            return String(cString: buf)
        }
        return key
    }

    public static func enumName(_ lang: String, kind: Int32, value: Int32, monitorHz: Int32) -> String {
        var buf = [CChar](repeating: 0, count: 256)
        let written = alchemy_get_enum_name(lang, kind, value, monitorHz, &buf, Int32(buf.count))
        if written > 0 {
            return String(cString: buf)
        }
        return ""
    }
}

// MARK: - Observable ViewModel

@available(macOS 13.0, *)
public final class MacWallpaperViewModel: ObservableObject {
    public weak var delegate: MacWallpaperController?

    @Published public var settings: AlchemySettingsC
    @Published public var language: String = "en"
    @Published public var isPaused: Bool = false
    @Published public var isWallpaperAttached: Bool = true
    @Published public var monitorHz: Int = 60
    @Published public var rendererLabel: String = "Metal"
    @Published public var isLiveAudioActive: Bool = false
    @Published public var audioPermissionGranted: Bool = true
    @Published public var currentEffectName: String = "Atom Balls · Comb Shear"
    @Published public var peakL: Float = 0.0
    @Published public var peakR: Float = 0.0
    @Published public var holdL: Float = 0.0
    @Published public var holdR: Float = 0.0
    @Published public var previewImage: CGImage? = nil
    @Published public var autostartEnabled: Bool = false
    @Published public var activePresetIndex: Int = 0
    @Published public var selectedTab: Int = 0

    private var saveWorkItem: DispatchWorkItem?

    public init() {
        self.settings = MacWallpaperViewModel.makeClassicWmpDefaults()
        self.activePresetIndex = 0
    }

    public static func makeClassicWmpDefaults() -> AlchemySettingsC {
        var s = AlchemySettingsC()
        s.alchemy_style = 0          // ClassicWmp
        s.oscillation_mode = 0       // Auto
        s.upscale_mode = 2           // Bicubic
        s.frame_pacing = 0           // VSync
        s.render_scale_percent = 75
        s.sharpen_strength = 0.30
        s.brightness = 1.00
        s.contrast = 1.05
        s.saturation = 1.05
        s.glow_strength = 0.22
        s.audio_gain = 1.00
        s.smoothing = 0.60
        s.osc_speed = 1.00
        s.osc_energy = 0.80
        s.silence_timeout_sec = 1.50
        s.auto_pause_fullscreen = 1
        s.start_minimized = 0
        return s
    }

    public func syncFromHost(settings newSettings: AlchemySettingsC, language newLang: String, autostart: Bool) {
        self.settings = newSettings
        self.language = newLang.lowercased() == "ru" ? "ru" : "en"
        self.autostartEnabled = autostart
        self.activePresetIndex = MacWallpaperViewModel.detectMatchingPreset(newSettings)
    }

    public func updateLiveFrame(image: CGImage?, info: AlchemyFrameInfoC, effectName: String) {
        if let img = image {
            self.previewImage = img
        }
        let pl = min(max(info.peak_l, 0.0), 1.0)
        let pr = min(max(info.peak_r, 0.0), 1.0)
        self.peakL = pl
        self.peakR = pr
        self.holdL = pl >= self.holdL ? pl : max(0.0, self.holdL - 0.025)
        self.holdR = pr >= self.holdR ? pr : max(0.0, self.holdR - 0.025)
        self.isLiveAudioActive = info.is_live_audio_active != 0
        if !effectName.isEmpty && effectName != self.currentEffectName {
            self.currentEffectName = effectName
        }
    }

    public func t(_ key: String) -> String {
        return MacL10n.get(language, key)
    }

    public func enumName(_ kind: Int32, value: Int32) -> String {
        return MacL10n.enumName(language, kind: kind, value: value, monitorHz: Int32(monitorHz))
    }

    public func applySettings(save: Bool) {
        activePresetIndex = MacWallpaperViewModel.detectMatchingPreset(settings)
        if save {
            saveWorkItem?.cancel()
            saveWorkItem = nil
            delegate?.applySettings(settings, language: language, save: true)
        } else {
            delegate?.applySettings(settings, language: language, save: false)
            scheduleDebouncedSave()
        }
    }

    public func flushPendingSave() {
        if let pending = saveWorkItem {
            pending.cancel()
            saveWorkItem = nil
            delegate?.applySettings(settings, language: language, save: true)
        }
    }

    private func scheduleDebouncedSave() {
        saveWorkItem?.cancel()
        let work = DispatchWorkItem { [weak self] in
            guard let self = self else { return }
            self.saveWorkItem = nil
            self.delegate?.applySettings(self.settings, language: self.language, save: true)
        }
        saveWorkItem = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.35, execute: work)
    }

    public func applyMoodPreset(_ index: Int) {
        var s = settings
        switch index {
        case 0: // Classic WMP
            s.alchemy_style = 0
            s.upscale_mode = 2
            s.render_scale_percent = 75
            s.sharpen_strength = 0.30
            s.glow_strength = 0.22
            s.brightness = 1.00
            s.contrast = 1.05
            s.saturation = 1.05
            s.oscillation_mode = 0
            s.smoothing = 0.60
            s.osc_speed = 1.00
            s.osc_energy = 0.80
        case 1: // Neon Crisp
            s.alchemy_style = 1
            s.upscale_mode = 3
            s.render_scale_percent = 85
            s.sharpen_strength = 0.78
            s.glow_strength = 0.45
            s.brightness = 1.06
            s.contrast = 1.18
            s.saturation = 1.42
            s.oscillation_mode = 0
            s.osc_speed = 1.15
            s.osc_energy = 0.95
        case 2: // Midnight Chill
            s.alchemy_style = 2
            s.upscale_mode = 2
            s.render_scale_percent = 75
            s.sharpen_strength = 0.25
            s.glow_strength = 0.38
            s.brightness = 0.92
            s.contrast = 1.04
            s.saturation = 1.08
            s.oscillation_mode = 2
            s.smoothing = 0.78
            s.osc_speed = 0.65
            s.osc_energy = 0.60
        case 3: // Electric Pulse
            s.alchemy_style = 1
            s.upscale_mode = 3
            s.render_scale_percent = 80
            s.sharpen_strength = 0.65
            s.glow_strength = 0.55
            s.brightness = 1.05
            s.contrast = 1.16
            s.saturation = 1.32
            s.oscillation_mode = 3
            s.smoothing = 0.45
            s.osc_speed = 1.45
            s.osc_energy = 1.25
        default:
            return
        }
        settings = s
        activePresetIndex = index
        applySettings(save: true)
    }

    public func togglePause() {
        delegate?.togglePause()
    }

    public func nextEffect() {
        delegate?.nextEffect()
    }

    public func togglePreviewWindow() {
        delegate?.togglePreviewWindow()
    }

    public func resetDefaults() {
        saveWorkItem?.cancel()
        saveWorkItem = nil
        delegate?.resetDefaults()
    }

    public func setLanguage(_ lang: String) {
        let normalized = lang.lowercased() == "ru" ? "ru" : "en"
        guard normalized != language else { return }
        language = normalized
        applySettings(save: true)
    }

    public func setAutostart(_ enabled: Bool) {
        autostartEnabled = enabled
        delegate?.setAutostart(enabled)
    }

    public func openSettingsFolder() {
        delegate?.openSettingsFolder()
    }

    public func requestAudioPermission() {
        delegate?.requestAudioPermission()
    }

    public func hideToMenuBar() {
        flushPendingSave()
        delegate?.hideToMenuBar()
    }

    public func requestExit() {
        flushPendingSave()
        delegate?.requestExit()
    }

    private static func near(_ a: Float, _ b: Float) -> Bool {
        return abs(a - b) <= 0.015
    }

    public static func detectMatchingPreset(_ s: AlchemySettingsC) -> Int {
        if s.alchemy_style == 0
            && s.upscale_mode == 2
            && s.render_scale_percent == 75
            && near(s.sharpen_strength, 0.30)
            && near(s.glow_strength, 0.22)
            && near(s.brightness, 1.00)
            && near(s.contrast, 1.05)
            && near(s.saturation, 1.05)
            && s.oscillation_mode == 0
            && near(s.smoothing, 0.60)
            && near(s.osc_speed, 1.00)
            && near(s.osc_energy, 0.80) {
            return 0
        }
        if s.alchemy_style == 1
            && s.upscale_mode == 3
            && s.render_scale_percent == 85
            && near(s.sharpen_strength, 0.78)
            && near(s.glow_strength, 0.45)
            && near(s.brightness, 1.06)
            && near(s.contrast, 1.18)
            && near(s.saturation, 1.42)
            && s.oscillation_mode == 0
            && near(s.osc_speed, 1.15)
            && near(s.osc_energy, 0.95) {
            return 1
        }
        if s.alchemy_style == 2
            && s.upscale_mode == 2
            && s.render_scale_percent == 75
            && near(s.sharpen_strength, 0.25)
            && near(s.glow_strength, 0.38)
            && near(s.brightness, 0.92)
            && near(s.contrast, 1.04)
            && near(s.saturation, 1.08)
            && s.oscillation_mode == 2
            && near(s.smoothing, 0.78)
            && near(s.osc_speed, 0.65)
            && near(s.osc_energy, 0.60) {
            return 2
        }
        if s.alchemy_style == 1
            && s.upscale_mode == 3
            && s.render_scale_percent == 80
            && near(s.sharpen_strength, 0.65)
            && near(s.glow_strength, 0.55)
            && near(s.brightness, 1.05)
            && near(s.contrast, 1.16)
            && near(s.saturation, 1.32)
            && s.oscillation_mode == 3
            && near(s.smoothing, 0.45)
            && near(s.osc_speed, 1.45)
            && near(s.osc_energy, 1.25) {
            return 3
        }
        return -1
    }
}

// MARK: - Frutiger Aero Theme Palette

@available(macOS 13.0, *)
private enum AeroPalette {
    static let canvasTop = Color(red: 14.0 / 255.0, green: 24.0 / 255.0, blue: 42.0 / 255.0)
    static let canvasMid = Color(red: 8.0 / 255.0, green: 13.0 / 255.0, blue: 24.0 / 255.0)
    static let canvasBottom = Color(red: 5.0 / 255.0, green: 8.0 / 255.0, blue: 15.0 / 255.0)

    static let headerTop = Color(red: 26.0 / 255.0, green: 46.0 / 255.0, blue: 78.0 / 255.0)
    static let headerBottom = Color(red: 10.0 / 255.0, green: 17.0 / 255.0, blue: 31.0 / 255.0)

    static let cardTop = Color(red: 18.0 / 255.0, green: 29.0 / 255.0, blue: 49.0 / 255.0)
    static let cardBottom = Color(red: 11.0 / 255.0, green: 18.0 / 255.0, blue: 32.0 / 255.0)
    static let cardBorder = Color(red: 46.0 / 255.0, green: 82.0 / 255.0, blue: 128.0 / 255.0)

    static let cyanGlow = Color(red: 82.0 / 255.0, green: 222.0 / 255.0, blue: 255.0 / 255.0)
    static let emeraldGlow = Color(red: 58.0 / 255.0, green: 232.0 / 255.0, blue: 160.0 / 255.0)
    static let amberGlow = Color(red: 255.0 / 255.0, green: 186.0 / 255.0, blue: 78.0 / 255.0)
    static let goldAccent = Color(red: 248.0 / 255.0, green: 208.0 / 255.0, blue: 118.0 / 255.0)
    static let dangerRose = Color(red: 236.0 / 255.0, green: 98.0 / 255.0, blue: 118.0 / 255.0)

    static let textPrimary = Color(red: 240.0 / 255.0, green: 246.0 / 255.0, blue: 255.0 / 255.0)
    static let textSecondary = Color(red: 164.0 / 255.0, green: 190.0 / 255.0, blue: 222.0 / 255.0)
    static let textMuted = Color(red: 110.0 / 255.0, green: 136.0 / 255.0, blue: 170.0 / 255.0)
}

// MARK: - Window Drag Handle (Header Only)

@available(macOS 13.0, *)
private struct AeroHeaderDragRegion: NSViewRepresentable {
    func makeNSView(context: Context) -> NSView {
        return DragRegionNSView()
    }

    func updateNSView(_ nsView: NSView, context: Context) {}

    private final class DragRegionNSView: NSView {
        override func mouseDown(with event: NSEvent) {
            window?.performDrag(with: event)
        }
    }
}

// MARK: - Custom Aero Orb Emblem (Canvas)

@available(macOS 13.0, *)
private struct AeroOrbEmblemView: View {
    let size: CGFloat

    var body: some View {
        Canvas { context, canvasSize in
            let s = min(canvasSize.width, canvasSize.height)
            let rect = CGRect(x: 1.0, y: 1.0, width: s - 2.0, height: s - 2.0)

            let orbGrad = Gradient(colors: [
                Color(red: 0.16, green: 0.54, blue: 0.88),
                Color(red: 0.04, green: 0.09, blue: 0.18)
            ])
            context.fill(
                Path(ellipseIn: rect),
                with: .radialGradient(
                    orbGrad,
                    center: CGPoint(x: s * 0.42, y: s * 0.36),
                    startRadius: 1.0,
                    endRadius: s * 0.55
                )
            )

            let pad1 = s * 0.14
            let pad2 = s * 0.25
            let ring1 = CGRect(x: pad1, y: pad2, width: s - pad1 * 2.0, height: s - pad2 * 2.0)
            let ring2 = CGRect(x: pad2, y: pad1, width: s - pad2 * 2.0, height: s - pad1 * 2.0)
            context.stroke(
                Path(ellipseIn: ring1),
                with: .color(Color(red: 0.36, green: 0.89, blue: 1.0, opacity: 0.92)),
                lineWidth: max(1.3, s * 0.072)
            )
            context.stroke(
                Path(ellipseIn: ring2),
                with: .color(Color(red: 1.0, green: 0.72, blue: 0.38, opacity: 0.88)),
                lineWidth: max(1.2, s * 0.065)
            )

            let coreR = s * 0.24
            let glowR = coreR * 1.9
            context.fill(
                Path(ellipseIn: CGRect(x: (s - glowR) * 0.5, y: (s - glowR) * 0.5, width: glowR, height: glowR)),
                with: .color(Color(red: 0.47, green: 0.92, blue: 1.0, opacity: 0.42))
            )
            context.fill(
                Path(ellipseIn: CGRect(x: (s - coreR) * 0.5, y: (s - coreR) * 0.5, width: coreR, height: coreR)),
                with: .color(Color(red: 1.0, green: 0.97, blue: 0.82))
            )

            let glossRect = CGRect(x: s * 0.14, y: s * 0.06, width: s * 0.72, height: s * 0.40)
            context.fill(
                Path(ellipseIn: glossRect),
                with: .linearGradient(
                    Gradient(colors: [Color.white.opacity(0.62), Color.white.opacity(0.03)]),
                    startPoint: CGPoint(x: s * 0.5, y: glossRect.minY),
                    endPoint: CGPoint(x: s * 0.5, y: glossRect.maxY)
                )
            )

            context.stroke(
                Path(ellipseIn: rect),
                with: .color(Color(red: 0.51, green: 0.85, blue: 1.0, opacity: 0.72)),
                lineWidth: max(1.0, s * 0.04)
            )
        }
        .frame(width: size, height: size)
    }
}

// MARK: - Reusable Glass Surface & Aero Controls

@available(macOS 13.0, *)
private struct AeroGlassCard<Content: View>: View {
    let cornerRadius: CGFloat
    let subtleSheen: Bool
    let content: Content

    init(cornerRadius: CGFloat = 10.0, subtleSheen: Bool = true, @ViewBuilder content: () -> Content) {
        self.cornerRadius = cornerRadius
        self.subtleSheen = subtleSheen
        self.content = content()
    }

    var body: some View {
        content
            .background(
                ZStack(alignment: .top) {
                    RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                        .fill(
                            LinearGradient(
                                colors: [AeroPalette.cardTop, AeroPalette.cardBottom],
                                startPoint: .top,
                                endPoint: .bottom
                            )
                        )
                    if subtleSheen {
                        RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                            .fill(
                                LinearGradient(
                                    colors: [Color(red: 0.74, green: 0.91, blue: 1.0).opacity(0.11), Color.clear],
                                    startPoint: .top,
                                    endPoint: .center
                                )
                            )
                    }
                }
            )
            .overlay(
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .strokeBorder(AeroPalette.cardBorder.opacity(0.85), lineWidth: 1.0)
            )
    }
}

@available(macOS 13.0, *)
private struct AeroChromeOrbButton: View {
    let systemIcon: String
    let size: CGFloat
    let isDangerHover: Bool
    let tooltip: String
    let action: () -> Void

    @State private var hovered: Bool = false

    var body: some View {
        Button(action: action) {
            ZStack {
                Circle()
                    .fill(
                        LinearGradient(
                            colors: topBottomColors,
                            startPoint: .top,
                            endPoint: .bottom
                        )
                    )
                Ellipse()
                    .fill(
                        LinearGradient(
                            colors: [Color.white.opacity(0.42), Color.white.opacity(0.02)],
                            startPoint: .top,
                            endPoint: .bottom
                        )
                    )
                    .frame(width: size * 0.72, height: size * 0.42)
                    .offset(y: -size * 0.22)

                Circle()
                    .strokeBorder(rimColor, lineWidth: 1.0)

                Image(systemName: systemIcon)
                    .font(.system(size: size * 0.40, weight: .bold))
                    .foregroundColor(.white)
            }
            .frame(width: size, height: size)
            .shadow(color: haloColor, radius: hovered ? 5.0 : 0.0)
        }
        .buttonStyle(.plain)
        .onHover { hovered = $0 }
        .aeroHandCursor()
        .help(tooltip)
    }

    private var topBottomColors: [Color] {
        if isDangerHover && hovered {
            return [Color(red: 0.80, green: 0.24, blue: 0.32), Color(red: 0.36, green: 0.09, blue: 0.14)]
        }
        if hovered {
            return [Color(red: 0.17, green: 0.30, blue: 0.48), Color(red: 0.06, green: 0.10, blue: 0.18)]
        }
        return [Color(red: 0.11, green: 0.18, blue: 0.30), Color(red: 0.05, green: 0.09, blue: 0.15)]
    }

    private var rimColor: Color {
        if isDangerHover && hovered { return Color(red: 1.0, green: 0.60, blue: 0.66) }
        return hovered ? AeroPalette.cyanGlow.opacity(0.85) : Color(red: 0.30, green: 0.49, blue: 0.71).opacity(0.65)
    }

    private var haloColor: Color {
        if isDangerHover && hovered { return AeroPalette.dangerRose.opacity(0.55) }
        return AeroPalette.cyanGlow.opacity(0.45)
    }
}

@available(macOS 13.0, *)
private struct AeroPlayPauseOrb: View {
    let isPaused: Bool
    let tooltip: String
    let action: () -> Void

    @State private var hovered: Bool = false

    var body: some View {
        Button(action: action) {
            ZStack {
                Circle()
                    .fill(haloColor)
                    .frame(width: 54.0, height: 54.0)
                    .blur(radius: hovered ? 4.0 : 2.5)

                Circle()
                    .fill(
                        LinearGradient(
                            colors: bodyColors,
                            startPoint: .top,
                            endPoint: .bottom
                        )
                    )
                    .frame(width: 48.0, height: 48.0)

                // WMP 11 lower liquid bounce glow
                Ellipse()
                    .fill(
                        LinearGradient(
                            colors: [Color.clear, bounceColor],
                            startPoint: .top,
                            endPoint: .bottom
                        )
                    )
                    .frame(width: 30.0, height: 17.0)
                    .offset(y: 12.0)

                // WMP 11 upper glass specular crescent
                Ellipse()
                    .fill(
                        LinearGradient(
                            colors: [Color.white.opacity(0.70), Color.white.opacity(0.03)],
                            startPoint: .top,
                            endPoint: .bottom
                        )
                    )
                    .frame(width: 34.0, height: 21.0)
                    .offset(y: -11.0)

                Circle()
                    .strokeBorder(rimColor, lineWidth: 1.4)
                    .frame(width: 48.0, height: 48.0)

                Image(systemName: isPaused ? "play.fill" : "pause.fill")
                    .font(.system(size: 18.0, weight: .bold))
                    .foregroundColor(.white)
                    .offset(x: isPaused ? 1.5 : 0.0)
            }
            .frame(width: 52.0, height: 52.0)
        }
        .buttonStyle(.plain)
        .onHover { hovered = $0 }
        .aeroHandCursor()
        .help(tooltip)
    }

    private var bodyColors: [Color] {
        if isPaused {
            return hovered
                ? [Color(red: 1.0, green: 0.77, blue: 0.34), Color(red: 0.49, green: 0.28, blue: 0.07)]
                : [Color(red: 0.89, green: 0.62, blue: 0.19), Color(red: 0.46, green: 0.26, blue: 0.07)]
        }
        return hovered
            ? [Color(red: 0.24, green: 0.75, blue: 1.0), Color(red: 0.04, green: 0.22, blue: 0.53)]
            : [Color(red: 0.13, green: 0.59, blue: 0.96), Color(red: 0.04, green: 0.22, blue: 0.53)]
    }

    private var bounceColor: Color {
        return isPaused ? Color(red: 1.0, green: 0.90, blue: 0.58).opacity(0.45) : AeroPalette.cyanGlow.opacity(0.48)
    }

    private var rimColor: Color {
        return isPaused ? Color(red: 1.0, green: 0.88, blue: 0.59).opacity(0.92) : Color(red: 0.55, green: 0.91, blue: 1.0).opacity(0.92)
    }

    private var haloColor: Color {
        return isPaused ? AeroPalette.amberGlow.opacity(hovered ? 0.50 : 0.32) : AeroPalette.cyanGlow.opacity(hovered ? 0.52 : 0.35)
    }
}

@available(macOS 13.0, *)
private struct AeroPillButtonView: View {
    let title: String
    let systemIcon: String?
    let selected: Bool
    let isDanger: Bool
    let isTabStyle: Bool
    let height: CGFloat
    let fontSize: CGFloat
    let action: () -> Void

    @State private var hovered: Bool = false

    init(
        title: String,
        systemIcon: String? = nil,
        selected: Bool = false,
        isDanger: Bool = false,
        isTabStyle: Bool = false,
        height: CGFloat = 28.0,
        fontSize: CGFloat = 11.5,
        action: @escaping () -> Void
    ) {
        self.title = title
        self.systemIcon = systemIcon
        self.selected = selected
        self.isDanger = isDanger
        self.isTabStyle = isTabStyle
        self.height = height
        self.fontSize = fontSize
        self.action = action
    }

    var body: some View {
        let radius: CGFloat = isTabStyle ? 8.0 : height * 0.5
        Button(action: action) {
            HStack(spacing: 5.0) {
                if let icon = systemIcon {
                    Image(systemName: icon)
                        .font(.system(size: fontSize - 0.5, weight: .semibold))
                        .foregroundColor(iconColor)
                }
                Text(title)
                    .font(.system(size: fontSize, weight: selected || isTabStyle ? .semibold : .medium))
                    .foregroundColor(textColor)
                    .lineLimit(1)
            }
            .padding(.horizontal, 10.0)
            .frame(maxWidth: .infinity)
            .frame(height: height)
            .background(
                ZStack(alignment: .top) {
                    RoundedRectangle(cornerRadius: radius, style: .continuous)
                        .fill(LinearGradient(colors: fillColors, startPoint: .top, endPoint: .bottom))

                    RoundedRectangle(cornerRadius: radius, style: .continuous)
                        .fill(
                            LinearGradient(
                                colors: [Color.white.opacity(selected ? 0.28 : 0.14), Color.clear],
                                startPoint: .top,
                                endPoint: .center
                            )
                        )

                    if isTabStyle && selected {
                        VStack {
                            Spacer()
                            RoundedRectangle(cornerRadius: 2.0)
                                .fill(
                                    LinearGradient(
                                        colors: [AeroPalette.cyanGlow.opacity(0.15), AeroPalette.cyanGlow, AeroPalette.cyanGlow.opacity(0.15)],
                                        startPoint: .leading,
                                        endPoint: .trailing
                                    )
                                )
                                .frame(height: 2.5)
                                .padding(.horizontal, 8.0)
                        }
                    }
                }
            )
            .overlay(
                RoundedRectangle(cornerRadius: radius, style: .continuous)
                    .strokeBorder(borderColor, lineWidth: 1.0)
            )
        }
        .buttonStyle(.plain)
        .onHover { hovered = $0 }
        .aeroHandCursor()
    }

    private var fillColors: [Color] {
        if isDanger {
            return hovered
                ? [Color(red: 0.46, green: 0.15, blue: 0.20), Color(red: 0.28, green: 0.09, blue: 0.13)]
                : [Color(red: 0.24, green: 0.09, blue: 0.13), Color(red: 0.14, green: 0.06, blue: 0.09)]
        }
        if selected {
            return [Color(red: 0.12, green: 0.38, blue: 0.68), Color(red: 0.05, green: 0.19, blue: 0.40)]
        }
        if hovered {
            return [Color(red: 0.14, green: 0.26, blue: 0.42), Color(red: 0.06, green: 0.12, blue: 0.20)]
        }
        return [Color(red: 0.09, green: 0.15, blue: 0.24), Color(red: 0.04, green: 0.08, blue: 0.14)]
    }

    private var borderColor: Color {
        if isDanger { return hovered ? AeroPalette.dangerRose : Color(red: 0.47, green: 0.19, blue: 0.24) }
        if selected { return Color(red: 0.42, green: 0.83, blue: 1.0) }
        return hovered ? Color(red: 0.35, green: 0.70, blue: 0.93) : Color(red: 0.18, green: 0.31, blue: 0.47)
    }

    private var textColor: Color {
        if isDanger { return Color(red: 1.0, green: 0.76, blue: 0.79) }
        if selected { return Color.white }
        return hovered ? AeroPalette.textPrimary : AeroPalette.textSecondary
    }

    private var iconColor: Color {
        if isDanger { return Color(red: 1.0, green: 0.58, blue: 0.64) }
        if selected { return AeroPalette.cyanGlow }
        return textColor
    }
}

@available(macOS 13.0, *)
private struct AeroLangSwitchView: View {
    let isRu: Bool
    let tooltip: String
    let onSelect: (String) -> Void

    @State private var hovered: Bool = false

    var body: some View {
        ZStack {
            Capsule()
                .fill(Color(red: 0.05, green: 0.08, blue: 0.14))
                .overlay(
                    Capsule()
                        .strokeBorder(hovered ? AeroPalette.cyanGlow.opacity(0.85) : Color(red: 0.20, green: 0.35, blue: 0.54), lineWidth: 1.0)
                )

            HStack(spacing: 0.0) {
                if !isRu { Spacer(minLength: 0.0) }
                Capsule()
                    .fill(
                        LinearGradient(
                            colors: [Color(red: 0.20, green: 0.68, blue: 0.97), Color(red: 0.08, green: 0.35, blue: 0.69)],
                            startPoint: .top,
                            endPoint: .bottom
                        )
                    )
                    .overlay(Capsule().strokeBorder(Color(red: 0.59, green: 0.91, blue: 1.0).opacity(0.65), lineWidth: 0.8))
                    .frame(width: 33.0, height: 20.0)
                if isRu { Spacer(minLength: 0.0) }
            }
            .padding(.horizontal, 2.0)

            HStack(spacing: 0.0) {
                Text("RU")
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(isRu ? .white : AeroPalette.textMuted)
                    .frame(maxWidth: .infinity)
                Text("EN")
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(!isRu ? .white : AeroPalette.textMuted)
                    .frame(maxWidth: .infinity)
            }
        }
        .frame(width: 70.0, height: 24.0)
        .contentShape(Capsule())
        .onTapGesture {
            onSelect(isRu ? "en" : "ru")
        }
        .onHover { hovered = $0 }
        .aeroHandCursor()
        .help(tooltip)
    }
}

@available(macOS 13.0, *)
private struct AeroSliderView: View {
    let title: String
    let valueText: String
    let value: Double
    let minVal: Double
    let maxVal: Double
    let step: Double
    let muted: Bool
    let onChange: (Double) -> Void

    @State private var hovered: Bool = false
    @State private var dragging: Bool = false

    var body: some View {
        VStack(spacing: 6.0) {
            HStack(spacing: 6.0) {
                Text(title)
                    .font(.system(size: 11.5, weight: .regular))
                    .foregroundColor(muted ? AeroPalette.textMuted : AeroPalette.textPrimary)
                    .lineLimit(1)
                Spacer(minLength: 4.0)
                Text(valueText)
                    .font(.system(size: 11.0, weight: .bold, design: .monospaced))
                    .foregroundColor(muted ? AeroPalette.textMuted : AeroPalette.cyanGlow)
                    .frame(width: 58.0, height: 20.0)
                    .background(
                        RoundedRectangle(cornerRadius: 6.0, style: .continuous)
                            .fill(Color(red: 0.055, green: 0.094, blue: 0.165))
                    )
                    .overlay(
                        RoundedRectangle(cornerRadius: 6.0, style: .continuous)
                            .strokeBorder(
                                muted ? Color(red: 0.13, green: 0.20, blue: 0.31) : Color(red: 0.18, green: 0.38, blue: 0.60),
                                lineWidth: 1.0
                            )
                    )
            }

            GeometryReader { geo in
                let padX: CGFloat = 8.0
                let trackW: CGFloat = max(16.0, geo.size.width - padX * 2.0)
                let denom: Double = max(0.0001, maxVal - minVal)
                let ratio: CGFloat = CGFloat(min(max((value - minVal) / denom, 0.0), 1.0))
                let thumbX: CGFloat = padX + trackW * ratio
                let cy: CGFloat = geo.size.height * 0.5
                let thumbD: CGFloat = dragging ? 15.0 : (hovered ? 14.0 : 12.6)

                ZStack(alignment: .leading) {
                    // Recessed obsidian groove
                    Capsule()
                        .fill(
                            LinearGradient(
                                colors: [Color(red: 0.02, green: 0.035, blue: 0.067), Color(red: 0.07, green: 0.12, blue: 0.20)],
                                startPoint: .top,
                                endPoint: .bottom
                            )
                        )
                        .overlay(Capsule().strokeBorder(Color(red: 0.16, green: 0.28, blue: 0.44), lineWidth: 1.0))
                        .frame(width: trackW, height: 6.0)
                        .position(x: padX + trackW * 0.5, y: cy)

                    // Glowing sapphire-to-cyan progress bar
                    let fillW = max(0.0, thumbX - padX)
                    if fillW > 2.0 {
                        Capsule()
                            .fill(
                                LinearGradient(
                                    colors: muted
                                        ? [Color(red: 0.16, green: 0.27, blue: 0.40), Color(red: 0.28, green: 0.42, blue: 0.56)]
                                        : [Color(red: 0.09, green: 0.45, blue: 0.85), Color(red: 0.35, green: 0.91, blue: 1.0)],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .frame(width: fillW, height: 4.5)
                            .position(x: padX + fillW * 0.5, y: cy)
                    }

                    // Hover/drag halo
                    if dragging || hovered {
                        Circle()
                            .fill(AeroPalette.cyanGlow.opacity(dragging ? 0.36 : 0.24))
                            .frame(width: thumbD + 7.0, height: thumbD + 7.0)
                            .position(x: thumbX, y: cy)
                    }

                    // Illuminated glass orb thumb
                    Circle()
                        .fill(
                            LinearGradient(
                                colors: [
                                    Color.white,
                                    muted ? Color(red: 0.49, green: 0.60, blue: 0.73) : Color(red: 0.46, green: 0.85, blue: 1.0)
                                ],
                                startPoint: .top,
                                endPoint: .bottom
                            )
                        )
                        .overlay(
                            Circle().strokeBorder(
                                muted ? Color(red: 0.35, green: 0.49, blue: 0.63) : Color(red: 0.12, green: 0.57, blue: 0.93),
                                lineWidth: 1.3
                            )
                        )
                        .frame(width: thumbD, height: thumbD)
                        .position(x: thumbX, y: cy)
                }
                .contentShape(Rectangle())
                .gesture(
                    DragGesture(minimumDistance: 0.0)
                        .onChanged { gesture in
                            dragging = true
                            let rawRatio = Double((gesture.location.x - padX) / trackW)
                            let clamped = min(max(rawRatio, 0.0), 1.0)
                            var next = minVal + clamped * (maxVal - minVal)
                            if step > 0.0 {
                                next = minVal + (round((next - minVal) / step) * step)
                            }
                            next = min(max(next, minVal), maxVal)
                            onChange(next)
                        }
                        .onEnded { _ in
                            dragging = false
                        }
                )
            }
            .frame(height: 22.0)
        }
        .onHover { hovered = $0 }
        .aeroHandCursor()
    }
}

@available(macOS 13.0, *)
private struct AeroToggleView: View {
    let title: String
    let isOn: Bool
    let onToggle: (Bool) -> Void

    @State private var hovered: Bool = false

    var body: some View {
        HStack(spacing: 11.0) {
            ZStack(alignment: isOn ? .trailing : .leading) {
                Capsule()
                    .fill(
                        LinearGradient(
                            colors: isOn
                                ? [Color(red: 0.17, green: 0.76, blue: 0.95), Color(red: 0.08, green: 0.49, blue: 0.78)]
                                : [Color(red: 0.06, green: 0.10, blue: 0.17), Color(red: 0.04, green: 0.06, blue: 0.11)],
                            startPoint: .top,
                            endPoint: .bottom
                        )
                    )
                    .overlay(
                        Capsule()
                            .strokeBorder(
                                isOn ? Color(red: 0.50, green: 0.90, blue: 1.0)
                                    : (hovered ? Color(red: 0.33, green: 0.60, blue: 0.84) : Color(red: 0.19, green: 0.31, blue: 0.46)),
                                lineWidth: 1.0
                            )
                    )

                Circle()
                    .fill(
                        LinearGradient(
                            colors: [Color.white, isOn ? Color(red: 0.77, green: 0.94, blue: 1.0) : Color(red: 0.58, green: 0.67, blue: 0.78)],
                            startPoint: .top,
                            endPoint: .bottom
                        )
                    )
                    .frame(width: 16.0, height: 16.0)
                    .padding(2.0)
            }
            .frame(width: 40.0, height: 20.0)

            Text(title)
                .font(.system(size: 12.0, weight: .regular))
                .foregroundColor(hovered ? .white : AeroPalette.textPrimary)
                .lineLimit(1)

            Spacer(minLength: 0.0)
        }
        .frame(height: 26.0)
        .contentShape(Rectangle())
        .onTapGesture {
            onToggle(!isOn)
        }
        .onHover { hovered = $0 }
        .aeroHandCursor()
    }
}

private struct AeroDropdownOption: Identifiable {
    let id: Int32
    let title: String
}

@available(macOS 13.0, *)
private struct AeroDropdownField: View {
    let label: String
    let options: [AeroDropdownOption]
    let selectedValue: Int32
    let onSelect: (Int32) -> Void

    @State private var hovered: Bool = false

    private var selectedTitle: String {
        for item in options {
            if item.id == selectedValue { return item.title }
        }
        return options.first?.title ?? ""
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 4.0) {
            Text(label)
                .font(.system(size: 11.0, weight: .regular))
                .foregroundColor(AeroPalette.textSecondary)
                .lineLimit(1)

            Menu {
                ForEach(options) { item in
                    Button(action: { onSelect(item.id) }) {
                        if item.id == selectedValue {
                            Label(item.title, systemImage: "checkmark")
                        } else {
                            Text(item.title)
                        }
                    }
                }
            } label: {
                HStack(spacing: 4.0) {
                    Text(selectedTitle)
                        .font(.system(size: 11.0, weight: .regular))
                        .foregroundColor(AeroPalette.textPrimary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                    Spacer(minLength: 2.0)
                    Image(systemName: "chevron.down")
                        .font(.system(size: 9.5, weight: .semibold))
                        .foregroundColor(hovered ? AeroPalette.cyanGlow : AeroPalette.textSecondary)
                }
                .padding(.horizontal, 8.0)
                .frame(maxWidth: .infinity)
                .frame(height: 27.0)
                .background(
                    RoundedRectangle(cornerRadius: 6.0, style: .continuous)
                        .fill(
                            LinearGradient(
                                colors: [
                                    hovered ? Color(red: 0.10, green: 0.18, blue: 0.30) : Color(red: 0.055, green: 0.094, blue: 0.165),
                                    Color(red: 0.043, green: 0.074, blue: 0.133)
                                ],
                                startPoint: .top,
                                endPoint: .bottom
                            )
                        )
                )
                .overlay(
                    RoundedRectangle(cornerRadius: 6.0, style: .continuous)
                        .strokeBorder(
                            hovered ? Color(red: 0.35, green: 0.66, blue: 0.89) : Color(red: 0.19, green: 0.32, blue: 0.50),
                            lineWidth: 1.0
                        )
                )
            }
            .menuStyle(.borderlessButton)
            .menuIndicator(.hidden)
            .onHover { hovered = $0 }
            .aeroHandCursor()
        }
    }
}

// MARK: - Live Mini-Viewport & Segmented Stereo VU Meter

@available(macOS 13.0, *)
private struct StereoVuBarsView: View {
    let peakL: Float
    let peakR: Float
    let holdL: Float
    let holdR: Float

    var body: some View {
        Canvas { context, size in
            let leftPad: CGFloat = 15.0
            let barW: CGFloat = max(40.0, size.width - leftPad - 2.0)
            let barH: CGFloat = 5.5
            let gapY: CGFloat = 4.0

            let lLabel = Text("L").font(.system(size: 8.5, weight: .bold, design: .monospaced)).foregroundColor(AeroPalette.textMuted)
            let rLabel = Text("R").font(.system(size: 8.5, weight: .bold, design: .monospaced)).foregroundColor(AeroPalette.textMuted)
            context.draw(lLabel, at: CGPoint(x: 6.0, y: 2.0 + barH * 0.5))
            context.draw(rLabel, at: CGPoint(x: 6.0, y: 2.0 + barH + gapY + barH * 0.5))

            drawRow(context: &context, x: leftPad, y: 2.0, width: barW, height: barH, level: peakL, hold: holdL)
            drawRow(context: &context, x: leftPad, y: 2.0 + barH + gapY, width: barW, height: barH, level: peakR, hold: holdR)
        }
        .frame(height: 19.0)
    }

    private func drawRow(context: inout GraphicsContext, x: CGFloat, y: CGFloat, width: CGFloat, height: CGFloat, level: Float, hold: Float) {
        let segments = 44
        let segGap: CGFloat = 2.0
        let segW = max(2.0, (width - segGap * CGFloat(segments - 1)) / CGFloat(segments))
        let litCount = Int((level * Float(segments)).rounded())
        let holdIdx = hold > 0.02 ? min(segments - 1, Int((hold * Float(segments - 1)).rounded())) : -1

        for i in 0..<segments {
            let sx = x + CGFloat(i) * (segW + segGap)
            if sx + segW > x + width + 1.0 { break }
            let t = Float(i) / Float(segments - 1)

            let litColor: Color
            if t < 0.55 {
                litColor = Color(red: 0.17, green: 0.78, blue: 1.0)
            } else if t < 0.80 {
                litColor = Color(red: 0.23, green: 0.91, blue: 0.65)
            } else {
                litColor = Color(red: 1.0, green: 0.74, blue: 0.28)
            }

            let fill: Color
            if i < litCount {
                fill = litColor
            } else if i == holdIdx && holdIdx >= litCount {
                fill = litColor.opacity(0.84)
            } else {
                fill = Color(red: 0.08, green: 0.13, blue: 0.20)
            }

            context.fill(Path(CGRect(x: sx, y: y, width: segW, height: height)), with: .color(fill))
        }
    }
}

@available(macOS 13.0, *)
private struct AeroLiveViewport: View {
    @ObservedObject var vm: MacWallpaperViewModel

    var body: some View {
        VStack(spacing: 5.0) {
            ZStack {
                // Live Alchemy CGImage or fallback midnight plasma
                if let img = vm.previewImage {
                    Image(decorative: img, scale: 1.0, orientation: .up)
                        .resizable()
                        .interpolation(.medium)
                        .aspectRatio(contentMode: .fill)
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .clipped()
                } else {
                    ZStack {
                        LinearGradient(
                            colors: [Color(red: 0.04, green: 0.08, blue: 0.16), Color(red: 0.015, green: 0.03, blue: 0.06)],
                            startPoint: .topLeading,
                            endPoint: .bottomTrailing
                        )
                        RadialGradient(
                            colors: [Color(red: 0.15, green: 0.62, blue: 1.0).opacity(0.42), Color.clear],
                            center: .center,
                            startRadius: 4.0,
                            endRadius: 160.0
                        )
                    }
                }

                // Classic WMP curved Aero top glass reflection
                VStack(spacing: 0.0) {
                    LinearGradient(
                        colors: [Color(red: 0.82, green: 0.95, blue: 1.0).opacity(0.14), Color.clear],
                        startPoint: .top,
                        endPoint: .bottom
                    )
                    .frame(height: 44.0)
                    Spacer()
                    LinearGradient(
                        colors: [Color.clear, Color(red: 0.015, green: 0.03, blue: 0.06).opacity(0.72)],
                        startPoint: .top,
                        endPoint: .bottom
                    )
                    .frame(height: 34.0)
                }

                // 4-Corner Telemetry HUD
                VStack {
                    HStack(spacing: 8.0) {
                        // Top-left LIVE / PAUSED pill
                        HStack(spacing: 5.0) {
                            Circle()
                                .fill(vm.isPaused ? AeroPalette.amberGlow : AeroPalette.emeraldGlow)
                                .frame(width: 6.0, height: 6.0)
                            Text(vm.isPaused ? vm.t("preview.paused") : vm.t("preview.live"))
                                .font(.system(size: 9.5, weight: .bold))
                                .foregroundColor(AeroPalette.textPrimary)
                        }
                        .padding(.horizontal, 8.0)
                        .frame(height: 18.0)
                        .background(Capsule().fill(Color(red: 0.03, green: 0.055, blue: 0.10).opacity(0.72)))
                        .overlay(
                            Capsule().strokeBorder(
                                vm.isPaused ? AeroPalette.amberGlow : AeroPalette.cyanGlow.opacity(0.65),
                                lineWidth: 0.9
                            )
                        )

                        Spacer(minLength: 8.0)

                        // Top-right Active Effect pill
                        if !vm.currentEffectName.isEmpty {
                            HStack(spacing: 5.0) {
                                Rectangle()
                                    .fill(AeroPalette.goldAccent)
                                    .frame(width: 5.0, height: 5.0)
                                    .rotationEffect(.degrees(45.0))
                                Text("\(vm.t("hud.effect")): \(vm.currentEffectName)")
                                    .font(.system(size: 9.8, weight: .semibold))
                                    .foregroundColor(AeroPalette.textPrimary)
                                    .lineLimit(1)
                                    .truncationMode(.tail)
                            }
                            .padding(.horizontal, 8.0)
                            .frame(height: 18.0)
                            .background(Capsule().fill(Color(red: 0.03, green: 0.06, blue: 0.11).opacity(0.72)))
                            .overlay(Capsule().strokeBorder(Color(red: 0.46, green: 0.73, blue: 0.97).opacity(0.55), lineWidth: 0.9))
                        }
                    }

                    Spacer()

                    HStack(spacing: 8.0) {
                        let pacingShort = vm.enumName(Int32(ALCHEMY_ENUM_PACING_SHORT), value: vm.settings.frame_pacing)
                        Text("\(vm.rendererLabel)  •  \(pacingShort)")
                            .font(.system(size: 10.5, weight: .semibold))
                            .foregroundColor(Color(red: 0.84, green: 0.91, blue: 0.99))
                            .lineLimit(1)

                        Spacer(minLength: 8.0)

                        HStack(spacing: 5.0) {
                            Circle()
                                .fill(audioDotColor)
                                .frame(width: 6.0, height: 6.0)
                            Text(audioBadgeText)
                                .font(.system(size: 10.0, weight: .semibold))
                                .foregroundColor(AeroPalette.textPrimary)
                                .lineLimit(1)
                        }
                        .padding(.horizontal, 8.0)
                        .frame(height: 18.0)
                        .background(Capsule().fill(Color(red: 0.03, green: 0.06, blue: 0.11).opacity(0.72)))
                        .overlay(Capsule().strokeBorder(audioDotColor.opacity(0.50), lineWidth: 0.9))
                    }
                }
                .padding(.horizontal, 8.0)
                .padding(.vertical, 6.0)
            }
            .frame(height: 132.0)
            .clipShape(RoundedRectangle(cornerRadius: 7.0, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 7.0, style: .continuous)
                    .strokeBorder(Color(red: 0.36, green: 0.64, blue: 0.88).opacity(0.38), lineWidth: 1.0)
            )

            StereoVuBarsView(peakL: vm.peakL, peakR: vm.peakR, holdL: vm.holdL, holdR: vm.holdR)
        }
        .padding(5.0)
        .background(
            RoundedRectangle(cornerRadius: 10.0, style: .continuous)
                .fill(
                    LinearGradient(
                        colors: [Color(red: 0.055, green: 0.094, blue: 0.165), Color(red: 0.024, green: 0.04, blue: 0.07)],
                        startPoint: .top,
                        endPoint: .bottom
                    )
                )
        )
        .overlay(
            RoundedRectangle(cornerRadius: 10.0, style: .continuous)
                .strokeBorder(Color(red: 0.24, green: 0.43, blue: 0.66), lineWidth: 1.0)
        )
    }

    private var audioDotColor: Color {
        if vm.isPaused { return AeroPalette.amberGlow }
        return vm.isLiveAudioActive ? AeroPalette.emeraldGlow : AeroPalette.cyanGlow
    }

    private var audioBadgeText: String {
        if vm.isPaused { return vm.t("status.paused") }
        return vm.isLiveAudioActive ? vm.t("status.audio_live") : vm.t("status.audio_gen")
    }
}

// MARK: - Main Deck Subsections

@available(macOS 13.0, *)
private struct AeroHeaderBar: View {
    @ObservedObject var vm: MacWallpaperViewModel

    var body: some View {
        ZStack {
            // Glossy header gradient + upper glass reflection
            VStack(spacing: 0.0) {
                LinearGradient(
                    colors: [Color(red: 0.78, green: 0.93, blue: 1.0).opacity(0.18), Color.clear],
                    startPoint: .top,
                    endPoint: .bottom
                )
                .frame(height: 28.0)
                Spacer()
            }
            .background(
                LinearGradient(colors: [AeroPalette.headerTop, AeroPalette.headerBottom], startPoint: .top, endPoint: .bottom)
            )

            AeroHeaderDragRegion()

            HStack(spacing: 10.0) {
                AeroOrbEmblemView(size: 32.0)

                VStack(alignment: .leading, spacing: 2.0) {
                    HStack(spacing: 7.0) {
                        Text(vm.t("app.title").uppercased())
                            .font(.system(size: 13.5, weight: .bold))
                            .foregroundColor(AeroPalette.textPrimary)
                            .lineLimit(1)

                        Text(vm.t("app.badge"))
                            .font(.system(size: 8.5, weight: .bold))
                            .foregroundColor(AeroPalette.cyanGlow)
                            .padding(.horizontal, 7.0)
                            .padding(.vertical, 2.0)
                            .background(Capsule().fill(Color(red: 0.21, green: 0.70, blue: 1.0).opacity(0.18)))
                            .overlay(Capsule().strokeBorder(Color(red: 0.34, green: 0.83, blue: 1.0).opacity(0.58), lineWidth: 0.9))

                        Text(vm.t("app.by"))
                            .font(.system(size: 10.5, weight: .regular).italic())
                            .foregroundColor(AeroPalette.goldAccent)
                            .lineLimit(1)
                    }

                    Text(vm.t("app.tagline"))
                        .font(.system(size: 10.2, weight: .regular))
                        .foregroundColor(AeroPalette.textSecondary)
                        .lineLimit(1)
                }

                Spacer(minLength: 6.0)

                AeroLangSwitchView(
                    isRu: MacL10n.isRu(vm.language),
                    tooltip: vm.t("btn.lang_tip"),
                    onSelect: { vm.setLanguage($0) }
                )

                AeroChromeOrbButton(
                    systemIcon: "minus",
                    size: 25.0,
                    isDangerHover: false,
                    tooltip: vm.t("btn.minimize_tray_tip"),
                    action: { vm.hideToMenuBar() }
                )

                AeroChromeOrbButton(
                    systemIcon: "xmark",
                    size: 25.0,
                    isDangerHover: true,
                    tooltip: vm.t("btn.close_tray_tip"),
                    action: { vm.hideToMenuBar() }
                )
            }
            .padding(.horizontal, 14.0)
        }
        .frame(height: 56.0)
        .overlay(
            VStack {
                Spacer()
                Rectangle().fill(Color(red: 0.23, green: 0.42, blue: 0.65)).frame(height: 1.0)
            }
        )
    }
}

@available(macOS 13.0, *)
private struct AeroTransportDeck: View {
    @ObservedObject var vm: MacWallpaperViewModel

    var body: some View {
        AeroGlassCard(cornerRadius: 12.0, subtleSheen: true) {
            HStack(spacing: 8.0) {
                AeroPillButtonView(
                    title: vm.t("btn.next_effect"),
                    systemIcon: "forward.end.fill",
                    height: 30.0,
                    fontSize: 11.2,
                    action: { vm.nextEffect() }
                )
                .help(vm.t("btn.next_effect_tip"))

                AeroPillButtonView(
                    title: vm.t("btn.preview_window"),
                    systemIcon: "macwindow.on.rectangle",
                    height: 30.0,
                    fontSize: 11.2,
                    action: { vm.togglePreviewWindow() }
                )
                .help(vm.t("btn.preview_window_tip"))

                AeroPlayPauseOrb(
                    isPaused: vm.isPaused,
                    tooltip: vm.t("btn.play_pause_tip"),
                    action: { vm.togglePause() }
                )
                .padding(.horizontal, 2.0)

                AeroPillButtonView(
                    title: vm.t("btn.reset"),
                    systemIcon: "arrow.counterclockwise",
                    height: 30.0,
                    fontSize: 11.2,
                    action: { vm.resetDefaults() }
                )
                .frame(width: 90.0)
                .help(vm.t("btn.reset_tip"))

                // Live status chip
                HStack(spacing: 6.0) {
                    Circle()
                        .fill(stateDotColor)
                        .frame(width: 7.0, height: 7.0)
                        .shadow(color: stateDotColor.opacity(0.75), radius: 3.0)
                    Text(stateLabel)
                        .font(.system(size: 10.8, weight: .semibold))
                        .foregroundColor(AeroPalette.textSecondary)
                        .lineLimit(1)
                        .truncationMode(.tail)
                    Spacer(minLength: 0.0)
                }
                .padding(.horizontal, 9.0)
                .frame(width: 126.0, height: 30.0)
                .background(Capsule().fill(Color(red: 0.04, green: 0.067, blue: 0.12)))
                .overlay(Capsule().strokeBorder(Color(red: 0.16, green: 0.27, blue: 0.43), lineWidth: 1.0))
            }
            .padding(.horizontal, 10.0)
            .frame(height: 58.0)
        }
    }

    private var stateDotColor: Color {
        if vm.isPaused { return AeroPalette.amberGlow }
        return vm.isWallpaperAttached ? AeroPalette.emeraldGlow : AeroPalette.cyanGlow
    }

    private var stateLabel: String {
        if vm.isPaused { return vm.t("status.paused") }
        return vm.isWallpaperAttached ? vm.t("status.wallpaper_active") : vm.t("status.preview_mode")
    }
}

@available(macOS 13.0, *)
private struct AeroPresetsStrip: View {
    @ObservedObject var vm: MacWallpaperViewModel

    var body: some View {
        HStack(spacing: 6.0) {
            Text("\(vm.t("presets.label")):")
                .font(.system(size: 11.0, weight: .semibold))
                .foregroundColor(AeroPalette.textMuted)
                .frame(width: 82.0, alignment: .leading)
                .lineLimit(1)

            AeroPillButtonView(title: vm.t("preset.classic"), selected: vm.activePresetIndex == 0, height: 24.0, fontSize: 10.8) {
                vm.applyMoodPreset(0)
            }
            AeroPillButtonView(title: vm.t("preset.neon"), selected: vm.activePresetIndex == 1, height: 24.0, fontSize: 10.8) {
                vm.applyMoodPreset(1)
            }
            AeroPillButtonView(title: vm.t("preset.chill"), selected: vm.activePresetIndex == 2, height: 24.0, fontSize: 10.8) {
                vm.applyMoodPreset(2)
            }
            AeroPillButtonView(title: vm.t("preset.pulse"), selected: vm.activePresetIndex == 3, height: 24.0, fontSize: 10.8) {
                vm.applyMoodPreset(3)
            }
        }
    }
}

@available(macOS 13.0, *)
private struct AeroTabStrip: View {
    @ObservedObject var vm: MacWallpaperViewModel

    var body: some View {
        HStack(spacing: 8.0) {
            AeroPillButtonView(
                title: vm.t("tab.visuals"),
                systemIcon: "sparkles",
                selected: vm.selectedTab == 0,
                isTabStyle: true,
                height: 34.0,
                fontSize: 12.0,
                action: { vm.selectedTab = 0 }
            )
            AeroPillButtonView(
                title: vm.t("tab.audio"),
                systemIcon: "waveform",
                selected: vm.selectedTab == 1,
                isTabStyle: true,
                height: 34.0,
                fontSize: 12.0,
                action: { vm.selectedTab = 1 }
            )
            AeroPillButtonView(
                title: vm.t("tab.system"),
                systemIcon: "gearshape.fill",
                selected: vm.selectedTab == 2,
                isTabStyle: true,
                height: 34.0,
                fontSize: 12.0,
                action: { vm.selectedTab = 2 }
            )
        }
    }
}

// MARK: - Tab 0: Visuals & Upscale

@available(macOS 13.0, *)
private struct AeroVisualsTab: View {
    @ObservedObject var vm: MacWallpaperViewModel

    var body: some View {
        let pctUnit = vm.t("unit.percent")
        VStack(spacing: 14.0) {
            // 3-Column Dropdown Row: Alchemy Style | Upscaling | Frame Pacing
            HStack(spacing: 8.0) {
                AeroDropdownField(
                    label: vm.t("lbl.alchemy_style"),
                    options: [
                        AeroDropdownOption(id: 0, title: vm.enumName(Int32(ALCHEMY_ENUM_STYLE), value: 0)),
                        AeroDropdownOption(id: 1, title: vm.enumName(Int32(ALCHEMY_ENUM_STYLE), value: 1)),
                        AeroDropdownOption(id: 2, title: vm.enumName(Int32(ALCHEMY_ENUM_STYLE), value: 2))
                    ],
                    selectedValue: vm.settings.alchemy_style,
                    onSelect: { val in
                        vm.settings.alchemy_style = val
                        vm.applySettings(save: true)
                    }
                )
                .frame(width: 138.0)

                AeroDropdownField(
                    label: vm.t("lbl.upscale_mode"),
                    options: [
                        AeroDropdownOption(id: 0, title: vm.enumName(Int32(ALCHEMY_ENUM_UPSCALE), value: 0)),
                        AeroDropdownOption(id: 1, title: vm.enumName(Int32(ALCHEMY_ENUM_UPSCALE), value: 1)),
                        AeroDropdownOption(id: 2, title: vm.enumName(Int32(ALCHEMY_ENUM_UPSCALE), value: 2)),
                        AeroDropdownOption(id: 3, title: vm.enumName(Int32(ALCHEMY_ENUM_UPSCALE), value: 3))
                    ],
                    selectedValue: vm.settings.upscale_mode,
                    onSelect: { val in
                        vm.settings.upscale_mode = val
                        vm.applySettings(save: true)
                    }
                )
                .frame(width: 176.0)

                AeroDropdownField(
                    label: vm.t("lbl.frame_pacing"),
                    options: [
                        AeroDropdownOption(id: 0, title: vm.enumName(Int32(ALCHEMY_ENUM_PACING), value: 0)),
                        AeroDropdownOption(id: 1, title: vm.enumName(Int32(ALCHEMY_ENUM_PACING), value: 1)),
                        AeroDropdownOption(id: 2, title: vm.enumName(Int32(ALCHEMY_ENUM_PACING), value: 2)),
                        AeroDropdownOption(id: 3, title: vm.enumName(Int32(ALCHEMY_ENUM_PACING), value: 3)),
                        AeroDropdownOption(id: 4, title: vm.enumName(Int32(ALCHEMY_ENUM_PACING), value: 4))
                    ],
                    selectedValue: vm.settings.frame_pacing,
                    onSelect: { val in
                        vm.settings.frame_pacing = val
                        vm.applySettings(save: true)
                    }
                )
            }

            Rectangle().fill(Color(red: 0.18, green: 0.34, blue: 0.53)).frame(height: 1.0)

            // 6 Glossy Sliders in 2x3 Grid
            HStack(spacing: 18.0) {
                AeroSliderView(
                    title: vm.t("lbl.render_scale"),
                    valueText: "\(vm.settings.render_scale_percent)\(pctUnit)",
                    value: Double(vm.settings.render_scale_percent),
                    minVal: 25.0, maxVal: 100.0, step: 5.0,
                    muted: false,
                    onChange: { v in
                        vm.settings.render_scale_percent = Int32(v.rounded())
                        vm.applySettings(save: false)
                    }
                )

                AeroSliderView(
                    title: vm.t("lbl.sharpen"),
                    valueText: "\(Int((vm.settings.sharpen_strength * 100.0).rounded()))\(pctUnit)",
                    value: Double(vm.settings.sharpen_strength * 100.0),
                    minVal: 0.0, maxVal: 100.0, step: 1.0,
                    muted: vm.settings.upscale_mode != 3,
                    onChange: { v in
                        vm.settings.sharpen_strength = Float(v / 100.0)
                        vm.applySettings(save: false)
                    }
                )
            }

            HStack(spacing: 18.0) {
                AeroSliderView(
                    title: vm.t("lbl.glow"),
                    valueText: "\(Int((vm.settings.glow_strength * 100.0).rounded()))\(pctUnit)",
                    value: Double(vm.settings.glow_strength * 100.0),
                    minVal: 0.0, maxVal: 100.0, step: 1.0,
                    muted: false,
                    onChange: { v in
                        vm.settings.glow_strength = Float(v / 100.0)
                        vm.applySettings(save: false)
                    }
                )

                AeroSliderView(
                    title: vm.t("lbl.brightness"),
                    valueText: "\(Int((vm.settings.brightness * 100.0).rounded()))\(pctUnit)",
                    value: Double(vm.settings.brightness * 100.0),
                    minVal: 50.0, maxVal: 180.0, step: 1.0,
                    muted: false,
                    onChange: { v in
                        vm.settings.brightness = Float(v / 100.0)
                        vm.applySettings(save: false)
                    }
                )
            }

            HStack(spacing: 18.0) {
                AeroSliderView(
                    title: vm.t("lbl.contrast"),
                    valueText: "\(Int((vm.settings.contrast * 100.0).rounded()))\(pctUnit)",
                    value: Double(vm.settings.contrast * 100.0),
                    minVal: 50.0, maxVal: 180.0, step: 1.0,
                    muted: false,
                    onChange: { v in
                        vm.settings.contrast = Float(v / 100.0)
                        vm.applySettings(save: false)
                    }
                )

                AeroSliderView(
                    title: vm.t("lbl.saturation"),
                    valueText: "\(Int((vm.settings.saturation * 100.0).rounded()))\(pctUnit)",
                    value: Double(vm.settings.saturation * 100.0),
                    minVal: 0.0, maxVal: 200.0, step: 1.0,
                    muted: false,
                    onChange: { v in
                        vm.settings.saturation = Float(v / 100.0)
                        vm.applySettings(save: false)
                    }
                )
            }

            Spacer(minLength: 0.0)
        }
        .padding(.horizontal, 16.0)
        .padding(.vertical, 12.0)
    }
}

// MARK: - Tab 1: Oscillation & Audio

@available(macOS 13.0, *)
private struct AeroAudioTab: View {
    @ObservedObject var vm: MacWallpaperViewModel

    var body: some View {
        let pctUnit = vm.t("unit.percent")
        let secUnit = vm.t("unit.sec")

        VStack(spacing: 14.0) {
            AeroDropdownField(
                label: vm.t("lbl.osc_mode"),
                options: [
                    AeroDropdownOption(id: 0, title: vm.enumName(Int32(ALCHEMY_ENUM_OSC), value: 0)),
                    AeroDropdownOption(id: 1, title: vm.enumName(Int32(ALCHEMY_ENUM_OSC), value: 1)),
                    AeroDropdownOption(id: 2, title: vm.enumName(Int32(ALCHEMY_ENUM_OSC), value: 2)),
                    AeroDropdownOption(id: 3, title: vm.enumName(Int32(ALCHEMY_ENUM_OSC), value: 3)),
                    AeroDropdownOption(id: 4, title: vm.enumName(Int32(ALCHEMY_ENUM_OSC), value: 4)),
                    AeroDropdownOption(id: 5, title: vm.enumName(Int32(ALCHEMY_ENUM_OSC), value: 5))
                ],
                selectedValue: vm.settings.oscillation_mode,
                onSelect: { val in
                    vm.settings.oscillation_mode = val
                    vm.applySettings(save: true)
                }
            )

            Rectangle().fill(Color(red: 0.18, green: 0.34, blue: 0.53)).frame(height: 1.0)

            HStack(spacing: 18.0) {
                AeroSliderView(
                    title: vm.t("lbl.audio_gain"),
                    valueText: "\(Int((vm.settings.audio_gain * 100.0).rounded()))\(pctUnit)",
                    value: Double(vm.settings.audio_gain * 100.0),
                    minVal: 20.0, maxVal: 400.0, step: 5.0,
                    muted: false,
                    onChange: { v in
                        vm.settings.audio_gain = Float(v / 100.0)
                        vm.applySettings(save: false)
                    }
                )

                AeroSliderView(
                    title: vm.t("lbl.smoothing"),
                    valueText: "\(Int((vm.settings.smoothing * 100.0).rounded()))\(pctUnit)",
                    value: Double(vm.settings.smoothing * 100.0),
                    minVal: 0.0, maxVal: 95.0, step: 1.0,
                    muted: false,
                    onChange: { v in
                        vm.settings.smoothing = Float(v / 100.0)
                        vm.applySettings(save: false)
                    }
                )
            }

            HStack(spacing: 18.0) {
                AeroSliderView(
                    title: vm.t("lbl.osc_speed"),
                    valueText: "\(Int((vm.settings.osc_speed * 100.0).rounded()))\(pctUnit)",
                    value: Double(vm.settings.osc_speed * 100.0),
                    minVal: 20.0, maxVal: 300.0, step: 5.0,
                    muted: false,
                    onChange: { v in
                        vm.settings.osc_speed = Float(v / 100.0)
                        vm.applySettings(save: false)
                    }
                )

                AeroSliderView(
                    title: vm.t("lbl.osc_energy"),
                    valueText: "\(Int((vm.settings.osc_energy * 100.0).rounded()))\(pctUnit)",
                    value: Double(vm.settings.osc_energy * 100.0),
                    minVal: 20.0, maxVal: 150.0, step: 5.0,
                    muted: false,
                    onChange: { v in
                        vm.settings.osc_energy = Float(v / 100.0)
                        vm.applySettings(save: false)
                    }
                )
            }

            HStack(spacing: 18.0) {
                let secVal = String(format: "%.1f %@", Double(vm.settings.silence_timeout_sec), secUnit)
                AeroSliderView(
                    title: vm.t("lbl.silence_timeout"),
                    valueText: secVal,
                    value: Double(vm.settings.silence_timeout_sec * 10.0),
                    minVal: 5.0, maxVal: 100.0, step: 1.0,
                    muted: vm.settings.oscillation_mode != 0,
                    onChange: { v in
                        vm.settings.silence_timeout_sec = Float(v / 10.0)
                        vm.applySettings(save: false)
                    }
                )

                // Live Audio Telemetry / macOS Permission Card
                AeroGlassCard(cornerRadius: 8.0, subtleSheen: false) {
                    if !vm.audioPermissionGranted {
                        HStack(spacing: 8.0) {
                            VStack(alignment: .leading, spacing: 2.0) {
                                Text(vm.t("mac.audio_perm_title"))
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(AeroPalette.amberGlow)
                                    .lineLimit(1)
                                Text(vm.t("mac.audio_perm_hint"))
                                    .font(.system(size: 9.5, weight: .regular))
                                    .foregroundColor(AeroPalette.textSecondary)
                                    .lineLimit(1)
                            }
                            Spacer(minLength: 4.0)
                            AeroPillButtonView(
                                title: vm.t("mac.audio_perm_grant"),
                                selected: true,
                                height: 24.0,
                                fontSize: 10.0,
                                action: { vm.requestAudioPermission() }
                            )
                            .frame(width: 96.0)
                        }
                        .padding(.horizontal, 10.0)
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                    } else {
                        VStack(alignment: .leading, spacing: 3.0) {
                            Text(vm.isLiveAudioActive ? vm.t("status.audio_live") : vm.t("status.audio_gen"))
                                .font(.system(size: 11.0, weight: .bold))
                                .foregroundColor(vm.isLiveAudioActive ? AeroPalette.emeraldGlow : AeroPalette.cyanGlow)
                                .lineLimit(1)
                            Text(vm.enumName(Int32(ALCHEMY_ENUM_OSC), value: vm.settings.oscillation_mode))
                                .font(.system(size: 10.0, weight: .regular))
                                .foregroundColor(AeroPalette.textSecondary)
                                .lineLimit(1)
                        }
                        .padding(.horizontal, 10.0)
                        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
                    }
                }
                .frame(height: 48.0)
            }

            Spacer(minLength: 0.0)
        }
        .padding(.horizontal, 16.0)
        .padding(.vertical, 12.0)
    }
}

// MARK: - Tab 2: System & About

@available(macOS 13.0, *)
private struct AeroSystemTab: View {
    @ObservedObject var vm: MacWallpaperViewModel

    var body: some View {
        VStack(alignment: .leading, spacing: 10.0) {
            Text(vm.t("sec.system").uppercased())
                .font(.system(size: 10.5, weight: .bold))
                .foregroundColor(AeroPalette.cyanGlow)

            VStack(spacing: 6.0) {
                AeroToggleView(
                    title: vm.t("chk.autopause"),
                    isOn: vm.settings.auto_pause_fullscreen != 0,
                    onToggle: { on in
                        vm.settings.auto_pause_fullscreen = on ? 1 : 0
                        vm.applySettings(save: true)
                    }
                )

                AeroToggleView(
                    title: vm.t("chk.autostart"),
                    isOn: vm.autostartEnabled,
                    onToggle: { on in
                        vm.setAutostart(on)
                    }
                )

                AeroToggleView(
                    title: vm.t("chk.start_minimized"),
                    isOn: vm.settings.start_minimized != 0,
                    onToggle: { on in
                        vm.settings.start_minimized = on ? 1 : 0
                        vm.applySettings(save: true)
                    }
                )
            }

            // Nostalgic WMP Alchemy Tribute & yar_ep About Card
            AeroGlassCard(cornerRadius: 10.0, subtleSheen: true) {
                VStack(alignment: .leading, spacing: 8.0) {
                    HStack(alignment: .top, spacing: 12.0) {
                        AeroOrbEmblemView(size: 38.0)
                            .padding(.top, 2.0)

                        VStack(alignment: .leading, spacing: 3.0) {
                            Text(vm.t("about.title"))
                                .font(.system(size: 12.5, weight: .bold))
                                .foregroundColor(AeroPalette.goldAccent)
                                .lineLimit(1)

                            Text(vm.t("about.desc"))
                                .font(.system(size: 10.5, weight: .regular))
                                .foregroundColor(AeroPalette.textPrimary)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }

                    Text(vm.t("about.credits"))
                        .font(.system(size: 9.8, weight: .regular))
                        .foregroundColor(AeroPalette.textSecondary)
                        .fixedSize(horizontal: false, vertical: true)

                    Rectangle().fill(Color(red: 0.17, green: 0.31, blue: 0.49)).frame(height: 1.0)

                    HStack(spacing: 10.0) {
                        AeroPillButtonView(
                            title: vm.t("btn.open_data_folder"),
                            systemIcon: "folder.fill",
                            height: 27.0,
                            fontSize: 10.8,
                            action: { vm.openSettingsFolder() }
                        )
                        .frame(width: 214.0)

                        Spacer()
                    }
                }
                .padding(12.0)
            }

            Spacer(minLength: 0.0)
        }
        .padding(.horizontal, 16.0)
        .padding(.vertical, 12.0)
    }
}

// MARK: - Footer Bar

@available(macOS 13.0, *)
private struct AeroFooterBar: View {
    @ObservedObject var vm: MacWallpaperViewModel

    var body: some View {
        HStack(spacing: 8.0) {
            Text(vm.t("footer.hint"))
                .font(.system(size: 10.5, weight: .regular))
                .foregroundColor(AeroPalette.textMuted)
                .lineLimit(1)

            Spacer(minLength: 8.0)

            AeroPillButtonView(
                title: vm.t("btn.hide_tray"),
                systemIcon: "minus",
                height: 28.0,
                fontSize: 11.2,
                action: { vm.hideToMenuBar() }
            )
            .frame(width: 102.0)

            AeroPillButtonView(
                title: vm.t("btn.exit"),
                systemIcon: "power",
                isDanger: true,
                height: 28.0,
                fontSize: 11.2,
                action: { vm.requestExit() }
            )
            .frame(width: 94.0)
        }
        .padding(.horizontal, 16.0)
        .frame(height: 44.0)
        .background(
            LinearGradient(
                colors: [Color(red: 0.055, green: 0.094, blue: 0.165), Color(red: 0.027, green: 0.043, blue: 0.078)],
                startPoint: .top,
                endPoint: .bottom
            )
        )
        .overlay(
            VStack {
                Rectangle().fill(Color(red: 0.17, green: 0.31, blue: 0.48)).frame(height: 1.0)
                Spacer()
            }
        )
    }
}

// MARK: - Root Frutiger Aero Control Panel View

@available(macOS 13.0, *)
public struct FrutigerAeroControlPanelView: View {
    @ObservedObject var vm: MacWallpaperViewModel

    public init(viewModel: MacWallpaperViewModel) {
        self.vm = viewModel
    }

    public var body: some View {
        ZStack {
            // Deep obsidian-to-midnight sapphire canvas + top sapphire radial aura
            LinearGradient(
                stops: [
                    .init(color: AeroPalette.canvasTop, location: 0.0),
                    .init(color: AeroPalette.canvasMid, location: 0.42),
                    .init(color: AeroPalette.canvasBottom, location: 1.0)
                ],
                startPoint: .top,
                endPoint: .bottom
            )

            RadialGradient(
                colors: [Color(red: 0.11, green: 0.50, blue: 0.89).opacity(0.30), Color.clear],
                center: UnitPoint(x: 0.5, y: 0.08),
                startRadius: 10.0,
                endRadius: 310.0
            )

            VStack(spacing: 0.0) {
                AeroHeaderBar(vm: vm)

                VStack(spacing: 8.0) {
                    AeroLiveViewport(vm: vm)
                    AeroTransportDeck(vm: vm)
                    AeroPresetsStrip(vm: vm)
                    AeroTabStrip(vm: vm)

                    AeroGlassCard(cornerRadius: 10.0, subtleSheen: true) {
                        Group {
                            if vm.selectedTab == 0 {
                                AeroVisualsTab(vm: vm)
                            } else if vm.selectedTab == 1 {
                                AeroAudioTab(vm: vm)
                            } else {
                                AeroSystemTab(vm: vm)
                            }
                        }
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                    }
                    .frame(height: 312.0)
                }
                .padding(.horizontal, 16.0)
                .padding(.vertical, 10.0)

                Spacer(minLength: 0.0)

                AeroFooterBar(vm: vm)
            }
        }
        .frame(width: 584.0, height: 746.0)
        .clipShape(RoundedRectangle(cornerRadius: 12.0, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12.0, style: .continuous)
                .strokeBorder(Color(red: 0.29, green: 0.54, blue: 0.81), lineWidth: 1.1)
        )
    }
}

// MARK: - Borderless Draggable Glass NSWindow Controller

@available(macOS 13.0, *)
private final class AeroBorderlessWindow: NSWindow {
    override var canBecomeKey: Bool { return true }
    override var canBecomeMain: Bool { return true }

    override func cancelOperation(_ sender: Any?) {
        // Esc hides control panel cleanly to menu bar
        orderOut(nil)
        AeroCursors.shared.resetToSystemArrow()
    }
}

@available(macOS 13.0, *)
public final class FrutigerAeroWindowController: NSObject, NSWindowDelegate {
    public let window: NSWindow
    public let viewModel: MacWallpaperViewModel

    public init(viewModel: MacWallpaperViewModel) {
        self.viewModel = viewModel

        let win = AeroBorderlessWindow(
            contentRect: NSRect(x: 0.0, y: 0.0, width: 584.0, height: 746.0),
            styleMask: [.borderless, .miniaturizable],
            backing: .buffered,
            defer: false
        )
        win.title = "Alchemy Desktop · by yar_ep"
        win.isOpaque = false
        win.backgroundColor = .clear
        win.hasShadow = true
        win.isReleasedWhenClosed = false
        win.isMovableByWindowBackground = false
        win.level = .normal
        win.collectionBehavior = [.moveToActiveSpace]

        let rootView = FrutigerAeroControlPanelView(viewModel: viewModel)
        let hostingView = AeroCursorHostingView(rootView: rootView)
        hostingView.frame = NSRect(x: 0.0, y: 0.0, width: 584.0, height: 746.0)
        win.contentView = hostingView
        win.center()

        self.window = win
        super.init()
        win.delegate = self
    }

    public var isVisible: Bool {
        return window.isVisible
    }

    public func showAndFocus() {
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        window.orderFrontRegardless()
    }

    public func hideToMenuBar() {
        viewModel.flushPendingSave()
        AeroCursors.shared.resetToSystemArrow()
        window.orderOut(nil)
    }

    public func windowShouldClose(_ sender: NSWindow) -> Bool {
        hideToMenuBar()
        return false
    }

    public func windowDidResignKey(_ notification: Notification) {
        viewModel.flushPendingSave()
    }
}
