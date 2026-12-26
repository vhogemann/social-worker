import cors from "@fastify/cors";
import Fastify from "fastify";
import { healthRoutes } from "./routes/health.js";
import { motionRoutes } from "./routes/motion.js";
import { HyperFramesMotionRenderer } from "./services/hyperframes-runner.js";
export function buildApp(renderer) {
    const fastify = Fastify({ logger: true });
    fastify.register(cors, { origin: true });
    fastify.register(healthRoutes);
    fastify.register(motionRoutes, { renderer: renderer ?? new HyperFramesMotionRenderer() });
    return fastify;
}
