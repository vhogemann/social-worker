import { z } from "zod";

export const AspectRatioSchema = z.enum(["16:9", "9:16"]);
export type MotionAspectRatio = z.infer<typeof AspectRatioSchema>;

export const ThemeSchema = z.enum(["dark", "light"]);
export type MotionTheme = z.infer<typeof ThemeSchema>;

export const PresetIdSchema = z.enum([
  "lower_third",
  "stat_callout",
  "bar_chart",
  "callout_card",
  "code_reveal",
  "chapter_bumper",
]);
export type MotionPresetId = z.infer<typeof PresetIdSchema>;

export interface MotionPresetFieldDescriptor {
  name: string;
  label: string;
  type: "text" | "textarea" | "number" | "string_array" | "bar_items";
  required: boolean;
  placeholder?: string;
  description?: string;
}

export interface MotionPresetDescriptor {
  id: MotionPresetId;
  name: string;
  description: string;
  defaultDurationSeconds: number;
  recommendedLayout: "fullscreen_transparent";
  fields: MotionPresetFieldDescriptor[];
}

export const RenderMotionPresetRequestSchema = z.object({
  presetId: PresetIdSchema,
  aspectRatio: AspectRatioSchema.default("16:9"),
  durationSeconds: z.number().min(1.0).max(15.0).default(4.5),
  fps: z.number().int().min(24).max(30).default(30),
  theme: ThemeSchema.default("dark"),
  accentColor: z.string().regex(/^#[0-9a-fA-F]{6}$/).optional(),
  props: z.record(z.unknown()).default({}),
  outputRelativePath: z.string().min(1),
  posterRelativePath: z.string().min(1),
});

export type RenderMotionPresetRequest = z.infer<typeof RenderMotionPresetRequestSchema>;

export interface MotionRenderResult {
  outputPath: string;
  posterPath: string;
  width: number;
  height: number;
  durationSeconds: number;
  mimeType: "video/webm";
}

export interface BarChartItem {
  label: string;
  value: number;
  color?: string;
}

export const LowerThirdPropsSchema = z.object({
  title: z.string().min(1).max(120),
  subtitle: z.string().max(180).optional(),
  badge: z.string().max(40).optional(),
});

export const StatCalloutPropsSchema = z.object({
  value: z.number().finite(),
  prefix: z.string().max(12).optional(),
  suffix: z.string().max(16).optional(),
  decimals: z.number().int().min(0).max(3).default(0),
  label: z.string().min(1).max(120),
  sublabel: z.string().max(160).optional(),
  delta: z.string().max(40).optional(),
});

export const BarChartPropsSchema = z.object({
  title: z.string().min(1).max(120),
  subtitle: z.string().max(160).optional(),
  unit: z.string().max(16).optional(),
  items: z
    .array(
      z.object({
        label: z.string().min(1).max(60),
        value: z.number().finite().min(0),
        color: z.string().regex(/^#[0-9a-fA-F]{6}$/).optional(),
      })
    )
    .min(2)
    .max(6),
});

export const CalloutCardPropsSchema = z.object({
  headline: z.string().min(1).max(140),
  badge: z.string().max(40).optional(),
  bullets: z.array(z.string().min(1).max(180)).min(1).max(5).optional(),
  quote: z.string().max(320).optional(),
  attribution: z.string().max(100).optional(),
});

export const CodeRevealPropsSchema = z.object({
  title: z.string().max(100).optional(),
  language: z.string().max(32).default("typescript"),
  code: z.string().min(1).max(2000),
});

export const ChapterBumperPropsSchema = z.object({
  tag: z.string().max(40).optional(),
  title: z.string().min(1).max(100),
  subtitle: z.string().max(160).optional(),
});
