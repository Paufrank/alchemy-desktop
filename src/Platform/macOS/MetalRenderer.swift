import AppKit
import CoreGraphics
import Foundation
import Metal
import MetalKit
import QuartzCore
import simd

/// Exact 48-byte uniform buffer matching Shaders.metal UpscaleUniforms.
struct MetalUpscaleUniforms {
    var srcSize: SIMD4<Float> // (SrcW, SrcH, 1/SrcW, 1/SrcH)
    var fx1: SIMD4<Float>     // (UpscaleMode, SharpenStrength, GlowStrength, Brightness)
    var fx2: SIMD4<Float>     // (Contrast, Saturation, ChromaticShift, 0)
}

/// Shared Metal pipeline & single CPU->GPU BGRA32 texture uploader used by all
/// desktop wallpaper displays and the optional pop-out preview window.
final class MacMetalEngine {
    let device: MTLDevice
    let commandQueue: MTLCommandQueue
    let pipelineState: MTLRenderPipelineState
    let pointSampler: MTLSamplerState
    let linearSampler: MTLSamplerState

    private let lock = NSLock()
    private var bgraBuffer: UnsafeMutableRawPointer?
    private var bgraCapacityBytes: Int = 0
    private var srcTexture: MTLTexture?
    private var bufWidth: Int = 0
    private var bufHeight: Int = 0

    private var currentSettings: AlchemySettingsC = MacMetalEngine.defaultSettings()
    private var currentChromaticShift: Float = 0.0

    private static func defaultSettings() -> AlchemySettingsC {
        var s = AlchemySettingsC()
        s.alchemy_style = 0
        s.oscillation_mode = 0
        s.upscale_mode = 2
        s.frame_pacing = 0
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

    init?(device: MTLDevice) {
        guard let queue = device.makeCommandQueue() else { return nil }
        guard let library = MacMetalEngine.loadShaderLibrary(device: device),
              let vs = library.makeFunction(name: "VSMain"),
              let ps = library.makeFunction(name: "PSMain") else {
            return nil
        }

        let desc = MTLRenderPipelineDescriptor()
        desc.vertexFunction = vs
        desc.fragmentFunction = ps
        desc.colorAttachments[0].pixelFormat = .bgra8Unorm

        guard let pipeline = try? device.makeRenderPipelineState(descriptor: desc) else {
            return nil
        }

        let pointDesc = MTLSamplerDescriptor()
        pointDesc.minFilter = .nearest
        pointDesc.magFilter = .nearest
        pointDesc.mipFilter = .notMipmapped
        pointDesc.sAddressMode = .clampToEdge
        pointDesc.tAddressMode = .clampToEdge

        let linearDesc = MTLSamplerDescriptor()
        linearDesc.minFilter = .linear
        linearDesc.magFilter = .linear
        linearDesc.mipFilter = .notMipmapped
        linearDesc.sAddressMode = .clampToEdge
        linearDesc.tAddressMode = .clampToEdge

        guard let pSamp = device.makeSamplerState(descriptor: pointDesc),
              let lSamp = device.makeSamplerState(descriptor: linearDesc) else {
            return nil
        }

        self.device = device
        self.commandQueue = queue
        self.pipelineState = pipeline
        self.pointSampler = pSamp
        self.linearSampler = lSamp
    }

    deinit {
        if let buf = bgraBuffer {
            free(buf)
            bgraBuffer = nil
        }
    }

    private static func loadShaderLibrary(device: MTLDevice) -> MTLLibrary? {
        if let url = Bundle.main.url(forResource: "default", withExtension: "metallib"),
           let lib = try? device.makeLibrary(URL: url) {
            return lib
        }
        if let srcUrl = Bundle.main.url(forResource: "Shaders", withExtension: "metal"),
           let source = try? String(contentsOf: srcUrl, encoding: .utf8),
           let lib = try? device.makeLibrary(source: source, options: nil) {
            return lib
        }
        return device.makeDefaultLibrary()
    }

    func updateSettings(_ settings: AlchemySettingsC) {
        lock.lock()
        currentSettings = settings
        lock.unlock()
    }

    /// Renders ONE Alchemy frame into the shared BGRA32 buffer and uploads it ONCE to Metal.
    func stepAndUpload(
        alchemyHandle: UnsafeMutableRawPointer,
        targetWidth: Int,
        targetHeight: Int,
        scalePercent: Int
    ) -> AlchemyFrameInfoC {
        let clampedScale = max(25, min(100, scalePercent))
        let scaledW = max(160, min(3840, Int((Double(targetWidth) * Double(clampedScale) / 100.0).rounded()))) & ~1
        let scaledH = max(120, min(2160, Int((Double(targetHeight) * Double(clampedScale) / 100.0).rounded()))) & ~1

        lock.lock()
        defer { lock.unlock() }

        ensureBuffersLocked(width: scaledW, height: scaledH)
        var info = AlchemyFrameInfoC()
        guard let ptr = bgraBuffer, let tex = srcTexture else {
            return info
        }

        let ok = alchemy_render_frame(alchemyHandle, ptr, Int32(scaledW), Int32(scaledH), &info)
        if ok != 0 {
            let region = MTLRegionMake2D(0, 0, scaledW, scaledH)
            tex.replace(region: region, mipmapLevel: 0, withBytes: ptr, bytesPerRow: scaledW * 4)
            currentChromaticShift = info.chromatic_pulse
        }
        return info
    }

    /// Creates a lightweight CGImage snapshot of the latest BGRA32 frame for the mini-viewport.
    func makePreviewCGImage() -> CGImage? {
        lock.lock()
        defer { lock.unlock() }

        guard let ptr = bgraBuffer, bufWidth > 0, bufHeight > 0 else { return nil }
        let byteCount = bufWidth * bufHeight * 4
        let data = Data(bytes: ptr, count: byteCount)
        guard let provider = CGDataProvider(data: data as CFData) else { return nil }

        let colorSpace = CGColorSpaceCreateDeviceRGB()
        let bitmapInfo = CGBitmapInfo(
            rawValue: CGBitmapInfo.byteOrder32Little.rawValue | CGImageAlphaInfo.noneSkipFirst.rawValue
        )
        return CGImage(
            width: bufWidth,
            height: bufHeight,
            bitsPerComponent: 8,
            bitsPerPixel: 32,
            bytesPerRow: bufWidth * 4,
            space: colorSpace,
            bitmapInfo: bitmapInfo,
            provider: provider,
            decode: nil,
            shouldInterpolate: true,
            intent: .defaultIntent
        )
    }

    func drawInto(view: MTKView) {
        lock.lock()
        guard let tex = srcTexture, bufWidth > 0, bufHeight > 0 else {
            lock.unlock()
            return
        }
        let s = currentSettings
        let w = Float(bufWidth)
        let h = Float(bufHeight)
        let cs = max(0.0, min(1.0, currentChromaticShift))
        lock.unlock()

        guard let passDesc = view.currentRenderPassDescriptor,
              let drawable = view.currentDrawable,
              let cmdBuf = commandQueue.makeCommandBuffer(),
              let enc = cmdBuf.makeRenderCommandEncoder(descriptor: passDesc) else {
            return
        }

        var uniforms = MetalUpscaleUniforms(
            srcSize: SIMD4<Float>(w, h, 1.0 / w, 1.0 / h),
            fx1: SIMD4<Float>(Float(s.upscale_mode), s.sharpen_strength, s.glow_strength, s.brightness),
            fx2: SIMD4<Float>(s.contrast, s.saturation, cs, 0.0)
        )

        enc.setRenderPipelineState(pipelineState)
        enc.setFragmentTexture(tex, index: 0)
        enc.setFragmentSamplerState(pointSampler, index: 0)
        enc.setFragmentSamplerState(linearSampler, index: 1)
        enc.setFragmentBytes(&uniforms, length: MemoryLayout<MetalUpscaleUniforms>.stride, index: 0)
        enc.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: 3)
        enc.endEncoding()

        cmdBuf.present(drawable)
        cmdBuf.commit()
    }

    private func ensureBuffersLocked(width: Int, height: Int) {
        if width == bufWidth && height == bufHeight && bgraBuffer != nil && srcTexture != nil {
            return
        }

        let needed = width * height * 4
        if needed > bgraCapacityBytes || bgraBuffer == nil {
            if let old = bgraBuffer {
                free(old)
            }
            bgraBuffer = calloc(1, needed)
            bgraCapacityBytes = bgraBuffer != nil ? needed : 0
        }

        let texDesc = MTLTextureDescriptor.texture2DDescriptor(
            pixelFormat: .bgra8Unorm,
            width: width,
            height: height,
            mipmapped: false
        )
        texDesc.usage = [.shaderRead]
        texDesc.storageMode = .shared
        srcTexture = device.makeTexture(descriptor: texDesc)

        bufWidth = width
        bufHeight = height
    }
}

/// Passive MTKView driven synchronously by MacMetalEngine so multiple monitors
/// share a single Alchemy frame without redundant CPU work.
final class MetalWallpaperView: MTKView, MTKViewDelegate {
    private unowned let engine: MacMetalEngine

    init(frame: NSRect, engine: MacMetalEngine) {
        self.engine = engine
        super.init(frame: frame, device: engine.device)
        self.colorPixelFormat = .bgra8Unorm
        self.clearColor = MTLClearColor(red: 0, green: 0, blue: 0, alpha: 1)
        self.framebufferOnly = true
        self.isPaused = true
        self.enableSetNeedsDisplay = false
        self.delegate = self
        if let metalLayer = self.layer as? CAMetalLayer {
            metalLayer.displaySyncEnabled = true
            metalLayer.isOpaque = true
        }
    }

    @available(*, unavailable)
    required init(coder: NSCoder) {
        fatalError("init(coder:) has not been implemented")
    }

    func mtkView(_ view: MTKView, drawableSizeWillChange size: CGSize) {
        // Drawable size tracks window/backing scale automatically.
    }

    func draw(in view: MTKView) {
        engine.drawInto(view: view)
    }
}
