using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using ImGuiNET;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.OpenGL.Extensions.ImGui;
using Silk.NET.Windowing;

namespace TactileSim;

[StructLayout(LayoutKind.Sequential)]
public struct RenderVertex
{
    public Vector3 Position;
    public Vector4 Color;
    public float Size;

    public RenderVertex(Vector3 pos, Vector4 color, float size = 3.0f)
    {
        Position = pos;
        Color = color;
        Size = size;
    }
}

public sealed class NativeHandRenderer : IDisposable
{
    private readonly List<SaiSensoryNeuron> _neurons;
    private readonly Dictionary<int, SaiSensoryNeuron> _neuronById;

    private IWindow _window = null!;
    private GL _gl = null!;
    private IInputContext _input = null!;
    private ImGuiController _imgui = null!;
    private uint _shaderProgram;

    // Static GPU Buffers (Points & Lines)
    private (uint Vao, uint Vbo, int Count) _merkelCloud;
    private (uint Vao, uint Vbo, int Count) _neuronCenters;
    private (uint Vao, uint Vbo, int Count) _medianNerve;
    private (uint Vao, uint Vbo, int Count) _ulnarNerve;
    private (uint Vao, uint Vbo, int Count) _radialNerve;

    // Dynamic Inspector GPU Buffers
    private (uint Vao, uint Vbo, int Count) _inspectedPoints;
    private (uint Vao, uint Vbo, int Count) _inspectedLines;

    // UI & Layer Toggles
    private bool _showMerkelCloud = true;
    private bool _showNeuronCenters = true;
    private bool _showMedian = true;
    private bool _showUlnar = true;
    private bool _showRadial = true;
    private int _inspectIdInput = 0;
    private SaiSensoryNeuron? _inspectedNeuron;
    private string _statusText = "Enter a Neuron ID or click Pick Nearest";

    // Orbit Camera State
    private Vector3 _cameraTarget = Vector3.Zero;
    private float _cameraDistance = 220.0f;
    private float _yaw = 0.45f;
    private float _pitch = 0.35f;
    private bool _isDragging;
    private Vector2 _lastMousePos;

    public static void Show(List<SaiSensoryNeuron> neurons)
    {
        using var renderer = new NativeHandRenderer(neurons);
        renderer.Run();
    }

    public NativeHandRenderer(List<SaiSensoryNeuron> neurons)
    {
        _neurons = neurons;
        _neuronById = neurons.ToDictionary(n => n.Id);
    }

    public void Run()
    {
        var options = WindowOptions.Default;
        options.Size = new Vector2D<int>(1600, 950);
        options.Title = $"TactileSim Native 3D ({_neurons.Count:N0} Neurons)";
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
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.Enable(EnableCap.ProgramPointSize);
        _gl.ClearColor(Color.FromArgb(255, 17, 19, 24)); // #111318

        _shaderProgram = CreateShaderProgram();
        SetupMouseControls();
        BuildSceneGeometry();
    }

    private void BuildSceneGeometry()
    {
        // Auto-center camera on hand bounding box
        if (_neurons.Count > 0)
        {
            Vector3 min = new(float.MaxValue), max = new(float.MinValue);
            foreach (var n in _neurons)
            {
                min = Vector3.Min(min, n.Center);
                max = Vector3.Max(max, n.Center);
            }
            _cameraTarget = (min + max) * 0.5f;
            _cameraDistance = Vector3.Distance(min, max) * 1.35f;
        }

        // 1. ALL Merkel Complexes (No downsampling needed on native GPU)
        var merkelVerts = new List<RenderVertex>(_neurons.Sum(n => n.Complexes.Length));
        var merkelColor = new Vector4(1.0f, 0.84f, 0.04f, 0.35f); // #FFD60A
        foreach (var n in _neurons)
            foreach (var c in n.Complexes)
                merkelVerts.Add(new RenderVertex(c.Position, merkelColor, 2.0f));
        _merkelCloud = UploadBuffer(merkelVerts, BufferUsageARB.StaticDraw);

        // 2. ALL Neuron Centers colored by HandZone
        var centerVerts = new List<RenderVertex>(_neurons.Count);
        foreach (var n in _neurons)
            centerVerts.Add(new RenderVertex(n.Center, GetZoneColor(n.Zone), 3.5f));
        _neuronCenters = UploadBuffer(centerVerts, BufferUsageARB.StaticDraw);

        // 3. Nerve Trunks (Median, Ulnar, Radial)
        var medianLines = new List<RenderVertex>();
        var ulnarLines = new List<RenderVertex>();
        var radialLines = new List<RenderVertex>();

        var medianCol = new Vector4(0.20f, 0.84f, 0.29f, 0.55f);
        var ulnarCol = new Vector4(0.04f, 0.52f, 1.00f, 0.55f);
        var radialCol = new Vector4(0.75f, 0.35f, 0.95f, 0.55f);

        foreach (var n in _neurons)
        {
            var (nerveType, _) = PeripheralNerve.MapAnatomyToNerveAndDrg(n.Zone, n.Center);
            var (targetList, col) = nerveType switch
            {
                PeripheralNerveType.Median => (medianLines, medianCol),
                PeripheralNerveType.Ulnar => (ulnarLines, ulnarCol),
                _ => (radialLines, radialCol)
            };

            foreach (var sub in n.MyelinatedSubBranches)
                AddPolylineSegments(targetList, sub, col);

            AddPolylineSegments(targetList, n.MainAxonTrunkPath, col);
        }

        _medianNerve = UploadBuffer(medianLines, BufferUsageARB.StaticDraw);
        _ulnarNerve = UploadBuffer(ulnarLines, BufferUsageARB.StaticDraw);
        _radialNerve = UploadBuffer(radialLines, BufferUsageARB.StaticDraw);

        // 4. Empty Dynamic Inspector Buffers
        _inspectedPoints = UploadBuffer(Array.Empty<RenderVertex>(), BufferUsageARB.DynamicDraw);
        _inspectedLines = UploadBuffer(Array.Empty<RenderVertex>(), BufferUsageARB.DynamicDraw);
    }

    private void InspectNeuron(int neuronId)
    {
        if (!_neuronById.TryGetValue(neuronId, out var n))
        {
            _statusText = $"Neuron #{neuronId} not found.";
            return;
        }

        _inspectedNeuron = n;
        _inspectIdInput = neuronId;
        _statusText = $"Neuron #{n.Id} | {n.Zone} | {n.Heminodes.Length} Heminodes | {n.Complexes.Length} Complexes";

        var pts = new List<RenderVertex>();
        var lines = new List<RenderVertex>();

        // Merkel complexes (Yellow) & Heminodes (Crimson)
        foreach (var c in n.Complexes)
            pts.Add(new RenderVertex(c.Position, new Vector4(1.0f, 0.84f, 0.04f, 1.0f), 6.0f));
        foreach (var h in n.Heminodes)
            pts.Add(new RenderVertex(h.Position, new Vector4(1.0f, 0.18f, 0.33f, 1.0f), 8.0f));

        // Unmyelinated neurites (Orange) & Myelinated branches/trunk (Cyan)
        var unmyelCol = new Vector4(1.0f, 0.62f, 0.04f, 1.0f);
        var myelCol = new Vector4(0.0f, 1.0f, 1.0f, 1.0f);

        foreach (var path in n.UnmyelinatedNeuritePaths)
            AddPolylineSegments(lines, path, unmyelCol);
        foreach (var sub in n.MyelinatedSubBranches)
            AddPolylineSegments(lines, sub, myelCol);
        AddPolylineSegments(lines, n.MainAxonTrunkPath, myelCol);

        UpdateDynamicBuffer(ref _inspectedPoints, pts);
        UpdateDynamicBuffer(ref _inspectedLines, lines);
    }

    private void ClearInspectedNeuron()
    {
        _inspectedNeuron = null;
        _statusText = "Inspector cleared.";
        UpdateDynamicBuffer(ref _inspectedPoints, Array.Empty<RenderVertex>());
        UpdateDynamicBuffer(ref _inspectedLines, Array.Empty<RenderVertex>());
    }

    private void OnUpdate(double deltaTime) => _imgui.Update((float)deltaTime);

    private void OnRender(double deltaTime)
    {
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        _gl.UseProgram(_shaderProgram);

        // Compute View & Projection Matrices
        float aspect = (float)_window.Size.X / Math.Max(1, _window.Size.Y);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4f, aspect, 0.5f, 5000f);

        Vector3 eyeOffset = new(
            _cameraDistance * MathF.Cos(_pitch) * MathF.Sin(_yaw),
            _cameraDistance * MathF.Sin(_pitch),
            _cameraDistance * MathF.Cos(_pitch) * MathF.Cos(_yaw)
        );
        var view = Matrix4x4.CreateLookAt(_cameraTarget + eyeOffset, _cameraTarget, Vector3.UnitY);
        var mvp = view * proj;

        int mvpLoc = _gl.GetUniformLocation(_shaderProgram, "uMVP");
        unsafe { _gl.UniformMatrix4(mvpLoc, 1, false, (float*)&mvp); }

        // Draw Visible Layers
        if (_showMerkelCloud) DrawBuffer(_merkelCloud, PrimitiveType.Points);
        if (_showNeuronCenters) DrawBuffer(_neuronCenters, PrimitiveType.Points);

        _gl.LineWidth(1.5f);
        if (_showMedian) DrawBuffer(_medianNerve, PrimitiveType.Lines);
        if (_showUlnar) DrawBuffer(_ulnarNerve, PrimitiveType.Lines);
        if (_showRadial) DrawBuffer(_radialNerve, PrimitiveType.Lines);

        if (_inspectedNeuron != null)
        {
            _gl.LineWidth(3.5f);
            DrawBuffer(_inspectedLines, PrimitiveType.Lines);
            DrawBuffer(_inspectedPoints, PrimitiveType.Points);
        }

        DrawImGuiOverlay();
        _imgui.Render();
    }

    private void DrawImGuiOverlay()
    {
        ImGui.SetNextWindowPos(new Vector2(14, 14), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new Vector2(360, 310), ImGuiCond.FirstUseEver);
        ImGui.Begin("TactileSim 3D Inspector");
        ImGui.Text($"Neurons: {_neurons.Count:N0} | FPS: {ImGui.GetIO().Framerate:F0}");
        ImGui.Separator();
        ImGui.Checkbox("Merkel Receptor Cloud", ref _showMerkelCloud);
        ImGui.Checkbox("Neuron Arbor Centers", ref _showNeuronCenters);
        ImGui.Checkbox("Median Nerve Trunks", ref _showMedian);
        ImGui.Checkbox("Ulnar Nerve Trunks", ref _showUlnar);
        ImGui.Checkbox("Radial Nerve Trunks", ref _showRadial);
        ImGui.Separator();
        ImGui.InputInt("Neuron ID", ref _inspectIdInput);
        if (ImGui.Button("Show Arbor")) InspectNeuron(_inspectIdInput);
        ImGui.SameLine();
        if (ImGui.Button("Clear")) ClearInspectedNeuron();
        ImGui.TextWrapped(_statusText);
        ImGui.End();
    }
    private void SetupMouseControls()
    {
        if (_input.Mice.Count == 0) return;

        IMouse mouse = _input.Mice[0];

        mouse.MouseDown += (IMouse m, MouseButton btn) =>
        {
            if (btn == MouseButton.Left && !ImGui.GetIO().WantCaptureMouse)
            {
                _isDragging = true;
                _lastMousePos = m.Position;
            }
        };

        mouse.MouseUp += (IMouse m, MouseButton btn) =>
        {
            if (btn == MouseButton.Left)
                _isDragging = false;
        };

        mouse.MouseMove += (IMouse m, Vector2 pos) =>
        {
            if (!_isDragging) return;
            Vector2 delta = pos - _lastMousePos;
            _lastMousePos = pos;
            _yaw -= delta.X * 0.006f;
            _pitch = Math.Clamp(_pitch + delta.Y * 0.006f, -1.52f, 1.52f);
        };

        mouse.Scroll += (IMouse m, ScrollWheel wheel) =>
        {
            if (!ImGui.GetIO().WantCaptureMouse)
                _cameraDistance = Math.Clamp(_cameraDistance * MathF.Pow(0.9f, wheel.Y), 10f, 2000f);
        };
    }
    private static void AddPolylineSegments(List<RenderVertex> dest, Vector3[] path, Vector4 color)
    {
        for (int i = 0; i < path.Length - 1; i++)
        {
            dest.Add(new RenderVertex(path[i], color));
            dest.Add(new RenderVertex(path[i + 1], color));
        }
    }
    private unsafe (uint Vao, uint Vbo, int Count) UploadBuffer(IReadOnlyList<RenderVertex> vertices, BufferUsageARB usage)
    {
        uint vao = _gl.GenVertexArray();
        uint vbo = _gl.GenBuffer();
        _gl.BindVertexArray(vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
        var span = CollectionsMarshal.AsSpan(vertices as List<RenderVertex> ?? vertices.ToList());
        fixed (RenderVertex* ptr = span)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(span.Length * sizeof(RenderVertex)), ptr, usage);
        uint stride = (uint)sizeof(RenderVertex);
        // location 0: vec3 Position
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        // location 1: vec4 Color
        _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, stride, (void*)sizeof(Vector3));
        // location 2: float Size
        _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(2, 1, VertexAttribPointerType.Float, false, stride, (void*)(sizeof(Vector3) + sizeof(Vector4)));
        _gl.BindVertexArray(0);
        return (vao, vbo, span.Length);
    }
    private unsafe void UpdateDynamicBuffer(ref (uint Vao, uint Vbo, int Count) buf, IReadOnlyList<RenderVertex> vertices)
    {
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, buf.Vbo);
        var span = CollectionsMarshal.AsSpan(vertices as List<RenderVertex> ?? vertices.ToList());
        fixed (RenderVertex* ptr = span)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(span.Length * sizeof(RenderVertex)), ptr, BufferUsageARB.DynamicDraw);
        buf.Count = span.Length;
    }
    private void DrawBuffer((uint Vao, uint Vbo, int Count) buf, PrimitiveType type)
    {
        if (buf.Count == 0) return;
        _gl.BindVertexArray(buf.Vao);
        _gl.DrawArrays(type, 0, (uint)buf.Count);
    }
    private uint CreateShaderProgram()
    {
        string vertSrc = @"
            #version 330 core
            layout (location = 0) in vec3 aPos;
            layout (location = 1) in vec4 aColor;
            layout (location = 2) in float aSize;

            uniform mat4 uMVP;
            out vec4 vColor;

            void main()
            {
                gl_Position = uMVP * vec4(aPos, 1.0);
                gl_PointSize = aSize;
                vColor = aColor;
            }".TrimStart();

        string fragSrc = @"
            #version 330 core
            in vec4 vColor;
            out vec4 FragColor;

            void main()
            {
                FragColor = vColor;
            }".TrimStart();
        uint vs = CompileShader(ShaderType.VertexShader, vertSrc);
        uint fs = CompileShader(ShaderType.FragmentShader, fragSrc);
        uint prog = _gl.CreateProgram();
        _gl.AttachShader(prog, vs);
        _gl.AttachShader(prog, fs);
        _gl.LinkProgram(prog);
        _gl.DeleteShader(vs);
        _gl.DeleteShader(fs);
        return prog;
    }
    private uint CompileShader(ShaderType type, string src)
    {
        uint shader = _gl.CreateShader(type);
        _gl.ShaderSource(shader, src);
        _gl.CompileShader(shader);
        return shader;
    }
    private static Vector4 GetZoneColor(HandZone zone) => zone switch
    {
        HandZone.ThumbDistalPad or HandZone.IndexDistalPad or HandZone.MiddleDistalPad
        or HandZone.RingDistalPad or HandZone.PinkyDistalPad => new(1.00f, 0.23f, 0.19f, 0.90f),
        HandZone.IndexMiddle or HandZone.MiddleMiddle or HandZone.RingMiddle
        or HandZone.PinkyMiddle => new(1.00f, 0.58f, 0.00f, 0.90f),
        HandZone.ThumbProximal or HandZone.IndexProximal or HandZone.MiddleProximal
        or HandZone.RingProximal or HandZone.PinkyProximal => new(0.20f, 0.78f, 0.35f, 0.90f),
        HandZone.PalmDistal or HandZone.PalmThenar or HandZone.PalmHypothenar => new(0.00f, 0.48f, 1.00f, 0.90f),
        HandZone.PalmCentral => new(0.69f, 0.32f, 0.87f, 0.90f),
        HandZone.DorsalFingers => new(0.35f, 0.78f, 0.98f, 0.90f),
        HandZone.DorsalHand => new(0.39f, 0.82f, 1.00f, 0.90f),
        _ => new(0.56f, 0.56f, 0.58f, 0.90f)
    };
    private void OnClose()
    {
        _gl.DeleteProgram(_shaderProgram);
        foreach (var b in new[] { _merkelCloud, _neuronCenters, _medianNerve, _ulnarNerve, _radialNerve, _inspectedPoints, _inspectedLines })
        {
            _gl.DeleteVertexArray(b.Vao);
            _gl.DeleteBuffer(b.Vbo);
        }
        _imgui?.Dispose();
        _input?.Dispose();
        _gl?.Dispose();
    }
    public void Dispose() => _window?.Dispose();
}