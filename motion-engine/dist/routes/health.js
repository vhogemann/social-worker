export const healthRoutes = async (fastify) => {
    fastify.get("/health", async () => {
        return {
            status: "ok",
            service: "motion-engine",
            version: "1.0.0",
        };
    });
};
