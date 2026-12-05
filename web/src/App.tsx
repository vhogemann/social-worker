import React from "react";
import { BrowserRouter, Routes, Route, Navigate } from "react-router-dom";
import { AppLayout } from "./components/Navigation/AppLayout";
import { WorkflowsPage } from "./components/WorkflowsPanel/WorkflowsPage";
import { WorkflowDetailPage } from "./components/WorkflowDetail/WorkflowDetailPage";
import { WorkflowEditorPage } from "./components/WorkflowsPanel/WorkflowEditorPage";
import { DraftsPage } from "./components/Drafts/DraftsPage";
import { ComposerPage } from "./components/Composer/ComposerPage";
import { VideoProjectsPage } from "./components/VideoStudio/VideoProjectsPage";
import { VideoCapturePage } from "./components/VideoStudio/VideoCapturePage";
import { VideoStudioPage } from "./components/VideoStudio/VideoStudioPage";
import { TemplateStudioPage } from "./components/TemplateStudio/TemplateStudioPage";
import { TemplateEditorPage } from "./components/TemplateStudio/TemplateEditorPage";
import { SourcesLibraryPage } from "./components/SourcesLibrary/SourcesLibraryPage";
import { LogsPage } from "./components/Logs/LogsPage";
import { PrivacyPolicyPage } from "./components/Privacy/PrivacyPolicyPage";
import { ReviewOutboxPage } from "./components/Outbox/ReviewOutboxPage";
import { CalendarPage } from "./components/Calendar/CalendarPage";
import { SettingsPage } from "./components/Settings/SettingsPage";
import { ReplyAgentsPage } from "./components/ReplyAgents/ReplyAgentsPage";
import { ReplyAgentDetailPage } from "./components/ReplyAgents/ReplyAgentDetailPage";
import { LinkedInCallbackPage } from "./components/Settings/LinkedInCallbackPage";
import { MetaThreadsCallbackPage } from "./components/Settings/MetaThreadsCallbackPage";
import { TwitterCallbackPage } from "./components/Settings/TwitterCallbackPage";
import { InstagramCallbackPage } from "./components/Settings/InstagramCallbackPage";
import { MastodonCallbackPage } from "./components/Settings/MastodonCallbackPage";
import { GlobalErrorToaster } from "./components/common/GlobalErrorToaster";

export default function App() {
  return (
    <BrowserRouter>
      <AppLayout>
        <Routes>
          <Route path="/" element={<WorkflowsPage />} />
          <Route path="/reply-agents" element={<ReplyAgentsPage />} />
          <Route path="/reply-agents/:id" element={<ReplyAgentDetailPage />} />
          <Route path="/settings/reply-agents" element={<Navigate to="/reply-agents" replace />} />
          <Route path="/outbox" element={<ReviewOutboxPage />} />
          <Route path="/calendar" element={<CalendarPage />} />
          <Route path="/workflows" element={<Navigate to="/" replace />} />
          <Route path="/workflows/new" element={<WorkflowEditorPage />} />
          <Route path="/workflows/:id/edit" element={<WorkflowEditorPage />} />
          <Route path="/workflows/:id" element={<WorkflowDetailPage />} />
          <Route path="/workflows/:workflowId/draft" element={<ComposerPage />} />
          <Route path="/workflows/:workflowId/draft/:draftId" element={<ComposerPage />} />
          <Route path="/workflows/:workflowId/draft/:draftId/variant/:variantId" element={<ComposerPage />} />
          <Route path="/drafts" element={<DraftsPage />} />
          <Route path="/videos" element={<VideoProjectsPage />} />
          <Route path="/videos/new" element={<VideoCapturePage />} />
          <Route path="/videos/:id" element={<VideoStudioPage />} />
          <Route path="/composer" element={<ComposerPage />} />
          <Route path="/draft/:draftId" element={<ComposerPage />} />
          <Route path="/draft/:draftId/variant/:variantId" element={<ComposerPage />} />
          <Route path="/templates" element={<TemplateStudioPage />} />
          <Route path="/templates/editor" element={<TemplateEditorPage />} />
          <Route path="/templates/editor/:id" element={<TemplateEditorPage />} />
          <Route path="/sources" element={<SourcesLibraryPage />} />
          <Route path="/feeds" element={<Navigate to="/settings/feeds" replace />} />
          <Route path="/logs" element={<LogsPage />} />
          <Route path="/privacy" element={<PrivacyPolicyPage />} />
          <Route path="/settings" element={<Navigate to="/settings/account" replace />} />
          <Route path="/settings/:tab" element={<SettingsPage />} />
          <Route path="/oauth/callback/linkedin" element={<LinkedInCallbackPage />} />
          <Route path="/oauth/callback/threads" element={<MetaThreadsCallbackPage />} />
          <Route path="/oauth/callback/twitter" element={<TwitterCallbackPage />} />
          <Route path="/oauth/callback/instagram" element={<InstagramCallbackPage />} />
          <Route path="/oauth/callback/mastodon" element={<MastodonCallbackPage />} />
        </Routes>
        <GlobalErrorToaster />
      </AppLayout>
    </BrowserRouter>
  );
}
