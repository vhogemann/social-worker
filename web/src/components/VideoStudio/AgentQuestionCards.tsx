import React, { useState } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import type {
  VideoAgentQuestionAnswer,
  VideoAgentQuestionBatch,
} from "../../api/videos";

export interface AgentQuestionCardsProps {
  batches: VideoAgentQuestionBatch[];
  submitting: boolean;
  onSubmitBatch: (batchId: string, answers: VideoAgentQuestionAnswer[]) => Promise<void>;
}

export const AgentQuestionCards: React.FC<AgentQuestionCardsProps> = ({
  batches,
  submitting,
  onSubmitBatch,
}) => {
  const [selections, setSelections] = useState<Record<string, string[]>>({});
  const [freeTextMap, setFreeTextMap] = useState<Record<string, string>>({});

  const pendingBatches = batches.filter((b) => !b.isAnswered);
  if (pendingBatches.length === 0) {
    return null;
  }

  const toggleOption = (key: string, optionId: string, multiSelect: boolean) => {
    setSelections((prev) => {
      const current = prev[key] || [];
      if (!multiSelect) {
        return { ...prev, [key]: [optionId] };
      }
      const next = current.includes(optionId)
        ? current.filter((x) => x !== optionId)
        : [...current, optionId];
      return { ...prev, [key]: next };
    });
  };

  const handleBatchSubmit = async (batch: VideoAgentQuestionBatch) => {
    const answers: VideoAgentQuestionAnswer[] = batch.questions.map((q) => {
      const key = `${batch.batchId}:${q.id}`;
      return {
        questionId: q.id,
        selectedOptionIds: selections[key] || [],
        freeText: freeTextMap[key]?.trim() || null,
      };
    });
    await onSubmitBatch(batch.batchId, answers);
  };

  return (
    <Stack spacing={1.5} sx={{ mb: 2 }} data-testid="agent-question-cards">
      {pendingBatches.map((batch) => (
        <Card
          key={batch.batchId}
          variant="outlined"
          sx={{ borderRadius: 2.5, borderColor: "primary.main" }}
        >
          <CardContent sx={{ p: 2 }}>
            <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
              Editor Decision Needed
            </Typography>
            {batch.contextSummary && (
              <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 1.5 }}>
                {batch.contextSummary}
              </Typography>
            )}

            <Stack spacing={2}>
              {batch.questions.map((q) => {
                const key = `${batch.batchId}:${q.id}`;
                const selected = selections[key] || [];
                return (
                  <Box key={q.id}>
                    <Typography variant="body2" sx={{ fontWeight: 600, mb: 1 }}>
                      {q.prompt}
                    </Typography>

                    {q.options && q.options.length > 0 && (
                      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mb: 1 }}>
                        {q.options.map((opt) => {
                          const isSelected = selected.includes(opt.id);
                          return (
                            <Chip
                              key={opt.id}
                              label={opt.label}
                              clickable
                              color={isSelected ? "primary" : "default"}
                              variant={isSelected ? "filled" : "outlined"}
                              onClick={() => toggleOption(key, opt.id, q.multiSelect)}
                              disabled={submitting}
                            />
                          );
                        })}
                      </Stack>
                    )}

                    {q.allowFreeText && (
                      <TextField
                        size="small"
                        fullWidth
                        placeholder="Optional note or preference..."
                        value={freeTextMap[key] || ""}
                        onChange={(e) =>
                          setFreeTextMap((prev) => ({ ...prev, [key]: e.target.value }))
                        }
                        disabled={submitting}
                      />
                    )}
                  </Box>
                );
              })}

              <Button
                variant="contained"
                size="small"
                disabled={submitting}
                onClick={() => handleBatchSubmit(batch)}
                data-testid="submit-question-answers-btn"
              >
                {submitting ? "Sending..." : "Submit Decisions"}
              </Button>
            </Stack>
          </CardContent>
        </Card>
      ))}
    </Stack>
  );
};
