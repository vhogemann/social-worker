import { FastifyInstance } from 'fastify';
import { LinkCardRenderSchema } from '../types/link-card.js';
import { renderLinkCard } from '../services/link-card.service.js';

export async function linkCardRoutes(fastify: FastifyInstance) {
  fastify.post('/render/link-card', async (request, reply) => {
    const parseResult = LinkCardRenderSchema.safeParse(request.body);
    if (!parseResult.success) {
      return reply.status(400).send({
        error: 'Link card validation failed',
        issues: parseResult.error.issues,
      });
    }

    try {
      const result = await renderLinkCard(parseResult.data);

      reply
        .header('Content-Type', 'image/png')
        .header('X-Width', result.width.toString())
        .header('X-Height', result.height.toString())
        .send(result.buffer);
    } catch (err: any) {
      request.log.error(err, 'Failed to render link card');
      return reply.status(500).send({ error: `Link card render failed: ${err.message}` });
    }
  });
}
