import type { FastifyPluginAsync } from "fastify";
import { ZodError } from "zod";
import { MOTION_PRESETS } from "../presets/index.js";
import type { MotionRenderer } from "../services/hyperframes-runner.js";
import { PathSecurityError } from "../services/paths.js";
import { RenderMotionPresetRequestSchema } from "../types/motion.js";

export interface MotionRouteOptions {
  renderer: MotionRenderer;
}

export const motionRoutes: FastifyPluginAsync<MotionRouteOptions> = async (fastify, opts) => {
  fastify.get("/presets", async () => {
    return MOTION_PRESETS;
  });

  fastify.post("/render/preset", async (request, reply) => {
    try {
      const parsed = RenderMotionPresetRequestSchema.parse(request.body);
      const result = await opts.renderer.renderPreset(parsed);
      return reply.status(200).send(result);
    } catch (err) {
      if (err instanceof PathSecurityError) {
        return reply.status(400).send({ error: err.message });
      }
      if (err instanceof ZodError) {
        return reply.status(400).send({
          error: "Invalid motion preset render request.",
          details: err.issues,
        });
      }
      request.log.error(err, "Motion preset render failed.");
      return reply.status(500).send({
        error: err instanceof Error ? err.message : "Motion preset render failed.",
      });
    }
  });
};
