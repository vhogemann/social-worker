namespace SocialWorker.VisualClients.MotionEngine;

public interface IMotionEngineClient
{
    Task<IReadOnlyList<MotionPresetDescriptor>> ListPresetsAsync(CancellationToken ct = default);
    Task<MotionRenderResult> RenderPresetAsync(RenderMotionPresetRequest request, CancellationToken ct = default);
}
