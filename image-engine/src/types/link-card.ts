import { z } from 'zod';

export const LinkCardRenderSchema = z.object({
  url: z.string().min(1),
  domain: z.string().min(1).max(160),
  siteName: z.string().max(120).optional().nullable(),
  headline: z.string().min(1).max(240),
  excerpt: z.string().max(400).optional().nullable(),
  highlightQuote: z.string().max(260).optional().nullable(),
  badge: z.string().max(32).optional().nullable(),
  publishedDate: z.string().max(64).optional().nullable(),
  layout: z.enum(['large', 'compact']).default('large'),
  theme: z.enum(['dark', 'light']).default('dark'),
  thumbnailBase64: z.string().optional().nullable(),
  faviconBase64: z.string().optional().nullable(),
});

export type LinkCardRenderInput = z.infer<typeof LinkCardRenderSchema>;
