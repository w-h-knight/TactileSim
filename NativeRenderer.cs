using System.Drawing;
using System.Numerics;
using ImGuiNET;
using Silk.NET.Input;
using Silk.NET.OpenGL;
using Silk.NET.OpenGL.Extensions.ImGui;
using Silk.NET.Windowing;

public class NativeRenderer : IDisposable
{
    private IWindow _window = null!;
    private GL _gl = null!;
    private IInputContext _input = null!;
    private ImGuiController _imgui = null!;

    // Example simulation state variables
    private bool _isPaused = false;
    private float _stimulusIntensity = 1.0f;

    public void Run()
    {
        var options = WindowOptions.Default;
        options.Size = new Silk.NET.Maths.Vector2D<int>(1600, 900);
        options.Title = "3D Simulation Viewer";
        options.VSync = true;

        _window = Window.Create(options);
        _window.Load += OnLoad;
        _window.Update += OnUpdate;
        _window.Render += OnRender;
        _window.FramebufferResize += size => _gl.Viewport(size);
        _window.Closing += OnClose;

        _window.Run();
    }

    private void OnLoad()
    {
        _gl = _window.CreateOpenGL();
        _input = _window.CreateInput();
        _imgui = new ImGuiController(_gl, _window, _input);

        _gl.Enable(EnableCap.DepthTest);
        _gl.ClearColor(Color.FromArgb(255, 24, 26, 30));

        // TODO: Initialize Vertex Array Objects (VAOs), Buffers (VBO/EBO), and Shaders here
    }

    private void OnUpdate(double deltaTime)
    {
        // Update ImGui input state first
        _imgui.Update((float)deltaTime);

        if (!_isPaused)
        {
            // TODO: Step your C# simulation forward using deltaTime and _stimulusIntensity
        }
    }

    private void OnRender(double deltaTime)
    {
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        // 1. Draw your 3D scene here (bind shaders, set view/projection matrices, issue draw calls)

        // 2. Build your ImGui overlay (replaces your HTML/JS controls)
        DrawControlPanel();

        // 3. Render ImGui on top of the 3D scene
        _imgui.Render();
    }

    private void DrawControlPanel()
    {
        ImGui.Begin("Simulation Controls");

        if (ImGui.Button(_isPaused ? "Resume" : "Pause"))
            _isPaused = !_isPaused;

        ImGui.SliderFloat("Stimulus Force", ref _stimulusIntensity, 0.0f, 10.0f);
        ImGui.Text($"Frame Time: {1000.0f / ImGui.GetIO().Framerate:F2} ms ({ImGui.GetIO().Framerate:F0} FPS)");

        ImGui.End();
    }

    private void OnClose()
    {
        _imgui?.Dispose();
        _input?.Dispose();
        _gl?.Dispose();
    }

    public void Dispose() => _window?.Dispose();
}