import React, { useEffect, useRef } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import SendRoundedIcon from "@mui/icons-material/SendRounded";
import type {
  VideoAgentMessage,
  VideoAgentQuestionAnswer,
  VideoAgentQuestionBatch,
} from "../../api/videos";
import { AgentQuestionCards } from "./AgentQuestionCards";

export interface StudioAiChatPaneProps {
  messages: VideoAgentMessage[];
  questionBatches: VideoAgentQuestionBatch[];
  streamingText: string;
  activeTools: string[];
  sendingChat: boolean;
  chatInput: string;
  emptyHint: string;
  starterPrompts: string[];
  onChatInputChange: (value: string) => void;
  onSendChat: (e: React.FormEvent) => void;
  onSendPrompt: (prompt: string) => void;
  onAnswerQuestions: (batchId: string, answers: VideoAgentQuestionAnswer[]) => Promise<void>;
}

export const StudioAiChatPane: React.FC<StudioAiChatPaneProps> = ({
  messages,
  questionBatches,
  streamingText,
  activeTools,
  sendingChat,
  chatInput,
  emptyHint,
  starterPrompts,
  onChatInputChange,
  onSendChat,
  onSendPrompt,
  onAnswerQuestions,
}) => {
  const scrollRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const el = scrollRef.current;
    if (el && typeof el.scrollHeight === "number") {
      el.scrollTop = el.scrollHeight;
    }
  }, [messages.length, streamingText, activeTools.length]);

  return (
    <Box
      sx={{
        display: "flex",
        flexDirection: "column",
        height: "100%",
        minHeight: 0,
      }}
      data-testid="studio-ai-chat-pane"
    >
      <Box
        ref={scrollRef}
        className="studio-scroll"
        sx={{
          flex: 1,
          minHeight: 0,
          overflowY: "auto",
          p: 1.5,
          display: "flex",
          flexDirection: "column",
          gap: 1.25,
        }}
      >
        <AgentQuestionCards
          batches={questionBatches}
          submitting={sendingChat}
          onSubmitBatch={onAnswerQuestions}
        />

        {messages.length === 0 && !streamingText && (
          <Stack spacing={1.25}>
            <Typography variant="body2" color="text.secondary">
              {emptyHint}
            </Typography>
            <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
              {starterPrompts.map((prompt) => (
                <Chip
                  key={prompt}
                  size="small"
                  label={prompt}
                  variant="outlined"
                  clickable
                  disabled={sendingChat}
                  onClick={() => onSendPrompt(prompt)}
                  data-testid={`starter-chat-chip-${prompt.slice(0, 12).toLowerCase().replace(/[^a-z0-9]+/g, "-")}`}
                />
              ))}
            </Stack>
          </Stack>
        )}

        {messages.map((m) => (
          <Box
            key={m.id}
            sx={{
              alignSelf: m.role === "user" ? "flex-end" : "flex-start",
              maxWidth: "90%",
              p: 1.25,
              borderRadius: 2,
              bgcolor: m.role === "user" ? "primary.main" : "action.hover",
              color: m.role === "user" ? "primary.contrastText" : "text.primary",
              whiteSpace: "pre-wrap",
            }}
          >
            <Typography variant="body2">{m.content}</Typography>
          </Box>
        ))}

        {activeTools.length > 0 && (
          <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap>
            {activeTools.map((t) => (
              <Chip key={t} size="small" label={`Running ${t}...`} color="info" variant="outlined" />
            ))}
          </Stack>
        )}

        {streamingText && (
          <Box
            sx={{
              alignSelf: "flex-start",
              maxWidth: "90%",
              p: 1.25,
              borderRadius: 2,
              bgcolor: "action.hover",
              whiteSpace: "pre-wrap",
            }}
          >
            <Typography variant="body2">{streamingText}</Typography>
          </Box>
        )}
      </Box>

      <Box
        component="form"
        onSubmit={onSendChat}
        sx={{
          p: 1.25,
          flexShrink: 0,
          borderTop: 1,
          borderColor: "divider",
          bgcolor: "background.paper",
        }}
      >
        <Stack direction="row" spacing={0.75}>
          <TextField
            size="small"
            fullWidth
            placeholder="Ask AI Producer..."
            value={chatInput}
            onChange={(e) => onChatInputChange(e.target.value)}
            disabled={sendingChat}
            inputProps={{ "data-testid": "video-chat-input" }}
          />
          <Button
            type="submit"
            variant="contained"
            disabled={sendingChat || !chatInput.trim()}
            aria-label="Send message"
            data-testid="video-chat-send-btn"
            sx={{ minWidth: 42, px: 1 }}
          >
            <SendRoundedIcon fontSize="small" />
          </Button>
        </Stack>
      </Box>
    </Box>
  );
};
