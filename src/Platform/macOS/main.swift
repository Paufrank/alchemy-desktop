import AppKit
import CoreGraphics
import Foundation
import ImageIO
import Metal
import QuartzCore
import ServiceManagement
import UniformTypeIdentifiers

// MARK: - Headless CLI Self-Test (runs BEFORE NSApplication.shared.run())

private func runMacSelfTest(outPngPath: String) -> Int32 {
    let w: Int32 = 960
    let h: Int32 = 540
    guard let handle = alchemy_create(w, h) else {
        fputs("MACOS_SELF_TEST_FAIL alchemy_create returned nil\n", stderr)
        return 1
    }
    defer { alchemy_destroy(handle) }

    // 1. Verify Classic WMP defaults via non-destructive alchemy_load_settings (never touches user settings.ini)
    var loadedSettings = AlchemySettingsC()
    var langBuf = [CChar](repeating: 0, count: 16)
    alchemy_load_settings(handle, &loadedSettings, &langBuf, Int32(langBuf.count))
    guard loadedSettings.alchemy_style >= 0 && loadedSettings.alchemy_style <= 2,
          loadedSettings.upscale_mode >= 0 && loadedSettings.upscale_mode <= 3,
          loadedSettings.render_scale_percent >= 25 && loadedSettings.render_scale_percent <= 100 else {
        fputs("MACOS_SELF_TEST_FAIL invalid loaded settings style=\(loadedSettings.alchemy_style) upscale=\(loadedSettings.upscale_mode)\n", stderr)
        return 2
    }

    // 2. Verify RU & EN L10n + enum strings
    var l10nBuf = [CChar](repeating: 0, count: 256)
    let ruLen = alchemy_get_l10n("ru", "app.title", &l10nBuf, Int32(l10nBuf.count))
    let enLen = alchemy_get_l10n("en", "tab.visuals", &l10nBuf, Int32(l10nBuf.count))
    let enumLen = alchemy_get_enum_name("en", ALCHEMY_ENUM_STYLE, 1, 120, &l10nBuf, Int32(l10nBuf.count))
    guard ruLen > 0 && enLen > 0 && enumLen > 0 else {
        fputs("MACOS_SELF_TEST_FAIL localization bridge failed\n", stderr)
        return 3
    }

    // 3. Push synthetic stereo audio into AudioEngine
    var waveL = [Float](repeating: 0, count: 512)
    var waveR = [Float](repeating: 0, count: 512)
    for i in 0..<512 {
        let t = Float(i) / 512.0 * Float.pi * 2.0
        waveL[i] = sin(t * 4.0) * 0.65 + sin(t * 17.0) * 0.25
        waveR[i] = cos(t * 3.0) * 0.65 + sin(t * 13.0) * 0.25
    }
    waveL.withUnsafeBufferPointer { lp in
        waveR.withUnsafeBufferPointer { rp in
            if let lBase = lp.baseAddress, let rBase = rp.baseAddress {
                alchemy_push_audio(handle, lBase, rBase, 512)
            }
        }
    }

    // 4. Exercise ALL built-in presets in deterministic mode
    alchemy_set_deterministic(handle, 1)
    let presetCount = Int(alchemy_get_preset_count())
    guard presetCount >= 8 else {
        fputs("MACOS_SELF_TEST_FAIL expected >= 8 presets, got \(presetCount)\n", stderr)
        return 4
    }

    let pixelCount = Int(w) * Int(h)
    let byteCount = pixelCount * 4
    guard let rawBuf = calloc(1, byteCount) else {
        fputs("MACOS_SELF_TEST_FAIL alloc failed\n", stderr)
        return 5
    }
    defer { free(rawBuf) }

    var info = AlchemyFrameInfoC()
    var totalFrames = 0
    for p in 0..<presetCount {
        alchemy_select_preset(handle, Int32(p))
        let frames = (p == presetCount - 1) ? 40 : 14
        for _ in 0..<frames {
            let ok = alchemy_render_frame(handle, rawBuf, w, h, &info)
            if ok == 0 {
                fputs("MACOS_SELF_TEST_FAIL render_frame failed preset=\(p)\n", stderr)
                return 6
            }
            if p < 5 && info.chromatic_pulse != 0.0 {
                fputs("MACOS_SELF_TEST_FAIL classic preset chromatic_pulse != 0\n", stderr)
                return 7
            }
            totalFrames += 1
        }
    }

    // 5. Inspect alpha & non-black coverage
    let bytes = rawBuf.assumingMemoryBound(to: UInt8.self)
    var nonBlack = 0
    var badAlpha = 0
    for i in stride(from: 0, to: byteCount, by: 4) {
        if bytes[i] != 0 || bytes[i + 1] != 0 || bytes[i + 2] != 0 {
            nonBlack += 1
        }
        if bytes[i + 3] != 255 {
            badAlpha += 1
        }
    }
    let coveragePct = Double(nonBlack) * 100.0 / Double(pixelCount)
    guard badAlpha == 0, coveragePct > 5.0 else {
        fputs("MACOS_SELF_TEST_FAIL coverage=\(coveragePct)% badAlpha=\(badAlpha)\n", stderr)
        return 8
    }

    // 6. Export PNG via ImageIO CGImageDestination
    let data = Data(bytes: rawBuf, count: byteCount)
    guard let provider = CGDataProvider(data: data as CFData) else {
        fputs("MACOS_SELF_TEST_FAIL CGDataProvider failed\n", stderr)
        return 9
    }
    let bitmapInfo = CGBitmapInfo(
        rawValue: CGBitmapInfo.byteOrder32Little.rawValue | CGImageAlphaInfo.noneSkipFirst.rawValue
    )
    guard let cgImage = CGImage(
        width: Int(w),
        height: Int(h),
        bitsPerComponent: 8,
        bitsPerPixel: 32,
        bytesPerRow: Int(w) * 4,
        space: CGColorSpaceCreateDeviceRGB(),
        bitmapInfo: bitmapInfo,
        provider: provider,
        decode: nil,
        shouldInterpolate: false,
        intent: .defaultIntent
    ) else {
        fputs("MACOS_SELF_TEST_FAIL CGImage creation failed\n", stderr)
        return 10
    }

    let outUrl = URL(fileURLWithPath: outPngPath)
    let parentDir = outUrl.deletingLastPathComponent()
    try? FileManager.default.createDirectory(at: parentDir, withIntermediateDirectories: true, attributes: nil)
    guard let dest = CGImageDestinationCreateWithURL(outUrl as CFURL, UTType.png.identifier as CFString, 1, nil) else {
        fputs("MACOS_SELF_TEST_FAIL CGImageDestinationCreateWithURL failed\n", stderr)
        return 11
    }
    CGImageDestinationAddImage(dest, cgImage, nil)
    guard CGImageDestinationFinalize(dest) else {
        fputs("MACOS_SELF_TEST_FAIL CGImageDestinationFinalize failed\n", stderr)
        return 12
    }

    // 7. Validate Metal device/pipeline when GPU is present (headless CI VMs return nil -> non-fatal skip)
    let metalStatus: String
    if let dev = MTLCreateSystemDefaultDevice() {
        if MacMetalEngine(device: dev) != nil {
            metalStatus = "OK(\(dev.name))"
        } else {
            fputs("MACOS_SELF_TEST_FAIL Metal pipeline creation failed on \(dev.name)\n", stderr)
            return 13
        }
    } else {
        metalStatus = "HEADLESS_SKIP"
    }

    let pctStr = String(format: "%.1f", coveragePct)
    print("MACOS_SELF_TEST_OK presets=\(presetCount) frames=\(totalFrames) nonBlack=\(nonBlack)/\(pixelCount) (\(pctStr)%) badAlpha=\(badAlpha) metal=\(metalStatus) png=\(outPngPath)")
    return 0
}

// Check CLI flags at top-level before launching AppKit event loop
var cliSelfTestPng: String? = nil
var cliMinimized = false
var cliWindowed = false

let cliArgs = CommandLine.arguments
var argIdx = 1
while argIdx < cliArgs.count {
    let a = cliArgs[argIdx]
    if a == "--self-test", argIdx + 1 < cliArgs.count {
        cliSelfTestPng = cliArgs[argIdx + 1]
        argIdx += 2
        continue
    } else if a == "--minimized" || a == "-m" {
        cliMinimized = true
    } else if a == "--window" || a == "-w" {
        cliWindowed = true
    }
    argIdx += 1
}

if let pngPath = cliSelfTestPng {
    exit(runMacSelfTest(outPngPath: pngPath))
}

// MARK: - Menu Bar Icon Renderer (Glossy Sapphire + Gold Alchemy Orb)

private func makeMenuBarOrbIcon() -> NSImage {
    let ptSize: CGFloat = 18.0
    let pxSize = 36
    let rep = NSBitmapImageRep(
        bitmapDataPlanes: nil,
        pixelsWide: pxSize,
        pixelsHigh: pxSize,
        bitsPerSample: 8,
        samplesPerPixel: 4,
        hasAlpha: true,
        isPlanar: false,
        colorSpaceName: .deviceRGB,
        bytesPerRow: pxSize * 4,
        bitsPerPixel: 32
    )!
    rep.size = NSSize(width: ptSize, height: ptSize)

    NSGraphicsContext.saveGraphicsState()
    if let ctx = NSGraphicsContext(bitmapImageRep: rep) {
        NSGraphicsContext.current = ctx
        let cg = ctx.cgContext
        cg.setAllowsAntialiasing(true)
        cg.setShouldAntialias(true)

        let rect = CGRect(x: 2.0, y: 2.0, width: 32.0, height: 32.0)
        let cs = CGColorSpaceCreateDeviceRGB()

        // Sapphire-obsidian sphere
        cg.saveGState()
        cg.addEllipse(in: rect)
        cg.clip()
        if let grad = CGGradient(
            colorsSpace: cs,
            colors: [
                CGColor(red: 0.16, green: 0.56, blue: 0.95, alpha: 1.0),
                CGColor(red: 0.04, green: 0.12, blue: 0.28, alpha: 1.0)
            ] as CFArray,
            locations: [0.0, 1.0]
        ) {
            cg.drawRadialGradient(
                grad,
                startCenter: CGPoint(x: 15.0, y: 22.0),
                startRadius: 1.0,
                endCenter: CGPoint(x: 18.0, y: 18.0),
                endRadius: 18.0,
                options: [.drawsAfterEndLocation]
            )
        }

        // Cyan + gold intersecting orbital rings
        cg.saveGState()
        cg.translateBy(x: 18.0, y: 18.0)
        cg.rotate(by: -0.45)
        cg.setStrokeColor(CGColor(red: 0.35, green: 0.90, blue: 1.0, alpha: 0.95))
        cg.setLineWidth(2.4)
        cg.strokeEllipse(in: CGRect(x: -11.5, y: -5.5, width: 23.0, height: 11.0))
        cg.rotate(by: 0.95)
        cg.setStrokeColor(CGColor(red: 1.0, green: 0.75, blue: 0.36, alpha: 0.92))
        cg.setLineWidth(2.1)
        cg.strokeEllipse(in: CGRect(x: -11.0, y: -5.0, width: 22.0, height: 10.0))
        cg.restoreGState()

        // Luminous warm core
        cg.setFillColor(CGColor(red: 1.0, green: 0.98, blue: 0.88, alpha: 0.98))
        cg.fillEllipse(in: CGRect(x: 15.0, y: 15.0, width: 6.0, height: 6.0))
        cg.restoreGState()

        // Rim highlight
        cg.setStrokeColor(CGColor(red: 0.58, green: 0.90, blue: 1.0, alpha: 0.90))
        cg.setLineWidth(1.5)
        cg.strokeEllipse(in: rect)
    }
    NSGraphicsContext.restoreGraphicsState()

    let img = NSImage(size: NSSize(width: ptSize, height: ptSize))
    img.addRepresentation(rep)
    img.isTemplate = false
    return img
}

// MARK: - Main macOS AppDelegate & MacWallpaperController

@available(macOS 13.0, *)
final class AlchemyMacAppDelegate: NSObject, NSApplicationDelegate, MacWallpaperController {
    private var alchemyHandle: UnsafeMutableRawPointer?
    private var audioCapture: MacAudioCapture?
    private var metalEngine: MacMetalEngine?
    private var desktopHost: DesktopWallpaperHost?
    private var viewModel: MacWallpaperViewModel?
    private var windowController: FrutigerAeroWindowController?

    private var statusItem: NSStatusItem?
    private var openItem: NSMenuItem?
    private var pauseItem: NSMenuItem?
    private var nextEffectItem: NSMenuItem?
    private var previewItem: NSMenuItem?
    private var autostartItem: NSMenuItem?
    private var dataFolderItem: NSMenuItem?
    private var exitItem: NSMenuItem?

    private var renderTimer: DispatchSourceTimer?
    private var isPaused: Bool = false
    private var currentSettings: AlchemySettingsC = MacWallpaperViewModel.makeClassicWmpDefaults()
    private var currentLanguage: String = "en"
    private var lastPreviewUpdateTime: CFTimeInterval = 0.0
    private var lastFullscreenCheckTime: CFTimeInterval = 0.0
    private var fullscreenPaused: Bool = false
    private var currentPacingHz: Int = 60

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)

        let dev = MTLCreateSystemDefaultDevice()
        if let d = dev {
            metalEngine = MacMetalEngine(device: d)
        }

        let host = DesktopWallpaperHost(metalEngine: metalEngine)
        host.onScreensChanged = { [weak self] in
            self?.syncScreenMetrics()
        }
        desktopHost = host

        let initW = Int32(max(160, (host.primaryPixelWidth * 75) / 100) & ~1)
        let initH = Int32(max(120, (host.primaryPixelHeight * 75) / 100) & ~1)
        alchemyHandle = alchemy_create(initW, initH)

        // Load persisted settings (or Classic WMP defaults on first run)
        var s = MacWallpaperViewModel.makeClassicWmpDefaults()
        var langBuf = [CChar](repeating: 0, count: 16)
        if let h = alchemyHandle {
            alchemy_load_settings(h, &s, &langBuf, Int32(langBuf.count))
        }
        let loadedLang = String(cString: langBuf)
        currentSettings = s
        currentLanguage = loadedLang.lowercased() == "ru" ? "ru" : "en"
        metalEngine?.updateSettings(s)

        // Start CoreAudio Process Tap (macOS 14.2+) with clean fallback on macOS 13–14.1
        let cap = MacAudioCapture(alchemyHandle: alchemyHandle)
        let capOk = cap.start()
        audioCapture = cap

        // Attach wallpaper (unless --window standalone preview mode)
        if cliWindowed {
            host.togglePreviewWindow()
        } else {
            host.attachToDesktop()
        }

        // Initialize Frutiger Aero SwiftUI ViewModel & Window Controller
        let vm = MacWallpaperViewModel()
        vm.delegate = self
        vm.monitorHz = host.monitorRefreshHz
        vm.isWallpaperAttached = host.isAttached
        vm.rendererLabel = metalEngine != nil ? "Metal" : "CPU"
        vm.audioPermissionGranted = capOk
        vm.currentEffectName = readEffectName()
        vm.syncFromHost(settings: currentSettings, language: currentLanguage, autostart: isAutostartEnabled())
        viewModel = vm

        let wc = FrutigerAeroWindowController(viewModel: vm)
        windowController = wc

        setupMenuBar()
        startRenderLoop()

        let shouldOpen = !cliMinimized && !cliWindowed && currentSettings.start_minimized == 0
        if shouldOpen {
            wc.showAndFocus()
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        windowController?.showAndFocus()
        return true
    }

    func applicationWillTerminate(_ notification: Notification) {
        stopRenderLoop()
        audioCapture?.stop()
        audioCapture = nil
        desktopHost?.detachDesktop()
        desktopHost?.closePreviewWindow()
        if let h = alchemyHandle {
            alchemy_destroy(h)
            alchemyHandle = nil
        }
        AeroCursors.shared.resetToSystemArrow()
    }

    // MARK: - Menu Bar Status Item

    private func setupMenuBar() {
        let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let btn = item.button {
            btn.image = makeMenuBarOrbIcon()
            btn.toolTip = MacL10n.get(currentLanguage, "app.tray_tooltip")
        }

        let menu = NSMenu()
        let open = NSMenuItem(title: "", action: #selector(onMenuOpen), keyEquivalent: "")
        open.target = self
        menu.addItem(open)
        openItem = open

        menu.addItem(NSMenuItem.separator())

        let pause = NSMenuItem(title: "", action: #selector(onMenuPause), keyEquivalent: "")
        pause.target = self
        menu.addItem(pause)
        pauseItem = pause

        let nextEff = NSMenuItem(title: "", action: #selector(onMenuNextEffect), keyEquivalent: "")
        nextEff.target = self
        menu.addItem(nextEff)
        nextEffectItem = nextEff

        let prev = NSMenuItem(title: "", action: #selector(onMenuPreview), keyEquivalent: "")
        prev.target = self
        menu.addItem(prev)
        previewItem = prev

        menu.addItem(NSMenuItem.separator())

        let auto = NSMenuItem(title: "", action: #selector(onMenuAutostart), keyEquivalent: "")
        auto.target = self
        menu.addItem(auto)
        autostartItem = auto

        let folder = NSMenuItem(title: "", action: #selector(onMenuOpenFolder), keyEquivalent: "")
        folder.target = self
        menu.addItem(folder)
        dataFolderItem = folder

        menu.addItem(NSMenuItem.separator())

        let quit = NSMenuItem(title: "", action: #selector(onMenuExit), keyEquivalent: "q")
        quit.target = self
        menu.addItem(quit)
        exitItem = quit

        item.menu = menu
        statusItem = item
        refreshMenuBarLocalization()
    }

    private func refreshMenuBarLocalization() {
        let l = currentLanguage
        statusItem?.button?.toolTip = MacL10n.get(l, "app.tray_tooltip")
        openItem?.title = MacL10n.get(l, "tray.open")
        pauseItem?.title = isPaused ? MacL10n.get(l, "tray.resume") : MacL10n.get(l, "tray.pause")
        nextEffectItem?.title = MacL10n.get(l, "tray.next_effect")
        previewItem?.title = MacL10n.get(l, "tray.preview")
        autostartItem?.title = MacL10n.get(l, "tray.autostart")
        autostartItem?.state = isAutostartEnabled() ? .on : .off
        dataFolderItem?.title = MacL10n.get(l, "tray.data_folder")
        exitItem?.title = MacL10n.get(l, "tray.exit")
    }

    @objc private func onMenuOpen() { windowController?.showAndFocus() }
    @objc private func onMenuPause() { togglePause() }
    @objc private func onMenuNextEffect() { nextEffect() }
    @objc private func onMenuPreview() { togglePreviewWindow() }
    @objc private func onMenuAutostart() { setAutostart(!isAutostartEnabled()) }
    @objc private func onMenuOpenFolder() { openSettingsFolder() }
    @objc private func onMenuExit() { requestExit() }

    // MARK: - Pacing & Render Loop

    private func computeTargetHz() -> Int {
        let monHz = desktopHost?.monitorRefreshHz ?? 60
        switch currentSettings.frame_pacing {
        case 0: return max(30, monHz)              // VSync (native 60 / 120 Hz ProMotion)
        case 1: return max(15, monHz / 2)          // VSync / 2
        case 2: return 60
        case 3: return 30
        case 4: return 15
        default: return max(30, monHz)
        }
    }

    private func startRenderLoop() {
        stopRenderLoop()
        let hz = computeTargetHz()
        currentPacingHz = hz
        let intervalNs = UInt64(max(4_000_000, 1_000_000_000 / max(15, hz)))

        let timer = DispatchSource.makeTimerSource(flags: .strict, queue: DispatchQueue.main)
        timer.schedule(deadline: .now(), repeating: .nanoseconds(Int(intervalNs)), leeway: .milliseconds(1))
        timer.setEventHandler { [weak self] in
            self?.renderTick()
        }
        timer.resume()
        renderTimer = timer
    }

    private func stopRenderLoop() {
        if let t = renderTimer {
            t.cancel()
            renderTimer = nil
        }
    }

    private func renderTick() {
        guard !isPaused,
              let h = alchemyHandle,
              let engine = metalEngine,
              let host = desktopHost else {
            return
        }

        let now = CACurrentMediaTime()
        if !cliWindowed && currentSettings.auto_pause_fullscreen != 0 {
            if now - lastFullscreenCheckTime >= 0.5 {
                lastFullscreenCheckTime = now
                fullscreenPaused = host.isAnotherAppFullscreen()
            }
            if fullscreenPaused { return }
        } else {
            fullscreenPaused = false
        }

        let info = engine.stepAndUpload(
            alchemyHandle: h,
            targetWidth: host.primaryPixelWidth,
            targetHeight: host.primaryPixelHeight,
            scalePercent: Int(currentSettings.render_scale_percent)
        )
        host.presentAllViews()

        // Update mini-viewport & VU meters at ~30 FPS ONLY while Control Panel is visible
        if let wc = windowController, wc.isVisible, now - lastPreviewUpdateTime >= 0.033 {
            lastPreviewUpdateTime = now
            let img = engine.makePreviewCGImage()
            let effName = readEffectName()
            viewModel?.updateLiveFrame(image: img, info: info, effectName: effName)
        }
    }

    private func syncScreenMetrics() {
        guard let host = desktopHost else { return }
        viewModel?.monitorHz = host.monitorRefreshHz
        viewModel?.isWallpaperAttached = host.isAttached
        if computeTargetHz() != currentPacingHz {
            startRenderLoop()
        }
    }

    private func readEffectName() -> String {
        guard let h = alchemyHandle else { return "" }
        var buf = [CChar](repeating: 0, count: 128)
        let n = alchemy_get_effect_name(h, &buf, Int32(buf.count))
        return n > 0 ? String(cString: buf) : ""
    }

    private func isAutostartEnabled() -> Bool {
        return SMAppService.mainApp.status == .enabled
    }

    // MARK: - MacWallpaperController

    func applySettings(_ settings: AlchemySettingsC, language: String, save: Bool) {
        let prevPacing = currentSettings.frame_pacing
        let prevLang = currentLanguage
        currentSettings = settings
        currentLanguage = language.lowercased() == "ru" ? "ru" : "en"

        if let h = alchemyHandle {
            var copy = settings
            alchemy_apply_settings(h, &copy, currentLanguage, save ? 1 : 0)
        }
        metalEngine?.updateSettings(settings)

        if settings.frame_pacing != prevPacing {
            startRenderLoop()
        }
        if currentLanguage != prevLang {
            refreshMenuBarLocalization()
        }
    }

    func togglePause() {
        isPaused.toggle()
        viewModel?.isPaused = isPaused
        refreshMenuBarLocalization()
    }

    func nextEffect() {
        guard let h = alchemyHandle else { return }
        alchemy_next_effect(h)
        viewModel?.currentEffectName = readEffectName()
    }

    func togglePreviewWindow() {
        desktopHost?.togglePreviewWindow()
    }

    func resetDefaults() {
        guard let h = alchemyHandle else { return }
        var s = MacWallpaperViewModel.makeClassicWmpDefaults()
        var langBuf = [CChar](repeating: 0, count: 16)
        alchemy_reset_defaults(h, &s, &langBuf, Int32(langBuf.count))
        currentSettings = s
        metalEngine?.updateSettings(s)
        viewModel?.syncFromHost(settings: s, language: currentLanguage, autostart: isAutostartEnabled())
        startRenderLoop()
    }

    func setAutostart(_ enabled: Bool) {
        do {
            if enabled {
                try SMAppService.mainApp.register()
            } else {
                try SMAppService.mainApp.unregister()
            }
        } catch {
            // Unsigned / dev builds may require manual Login Items approval in System Settings
        }
        let actual = isAutostartEnabled()
        viewModel?.autostartEnabled = actual
        refreshMenuBarLocalization()
    }

    func openSettingsFolder() {
        var buf = [CChar](repeating: 0, count: 1024)
        let n = alchemy_get_settings_dir(&buf, Int32(buf.count))
        if n > 0 {
            let dirPath = String(cString: buf)
            try? FileManager.default.createDirectory(atPath: dirPath, withIntermediateDirectories: true, attributes: nil)
            NSWorkspace.shared.open(URL(fileURLWithPath: dirPath))
        }
    }

    func requestAudioPermission() {
        guard let cap = audioCapture else { return }
        cap.stop()
        let ok = cap.start()
        viewModel?.audioPermissionGranted = ok
        if !ok {
            if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_AudioCapture") {
                NSWorkspace.shared.open(url)
            }
        }
    }

    func hideToMenuBar() {
        windowController?.hideToMenuBar()
    }

    func requestExit() {
        NSApp.terminate(nil)
    }
}

// Launch AppKit main loop
if #available(macOS 13.0, *) {
    let app = NSApplication.shared
    let delegate = AlchemyMacAppDelegate()
    app.delegate = delegate
    app.run()
} else {
    fputs("Alchemy Desktop requires macOS 13.0 or later.\n", stderr)
    exit(1)
}
