package dev.march7th.honey.switcher.nativebridge

/**
 * JNI bridge to libm7switcher.so for locating mapped .so modules and applying user-supplied RVA patches.
 */
object NativePatchBridge {
    val isLoaded: Boolean by lazy {
        try {
            System.loadLibrary("m7switcher")
            true
        } catch (_: UnsatisfiedLinkError) {
            false
        }
    }

    @JvmStatic
    external fun nativeFindModuleBase(moduleName: String): Long

    @JvmStatic
    external fun nativeApplyHexPatch(moduleName: String, rva: Long, hexBytes: String): Boolean
}
