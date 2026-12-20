# Backend choice

The Avalonia.Wayland 12.2.2 NuGet XML documents UseWaylandWithFallback after
UsePlatformDetect. This delegates compatibility checks to Avalonia, unlike
testing WAYLAND_DISPLAY alone. Wayland supports EGL and lacks X11's explicit
GLX, Vulkan and software mode selection. Preserve those choices on X11.
Avalonia.Wayland and its NWayland dependency declare MIT in their manifests.
