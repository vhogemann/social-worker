import { expect, test } from "@playwright/test";
import { loginViaUi } from "../helpers/auth.js";

test.describe("Video Studio", () => {
  test.beforeEach(async ({ page }) => {
    await expect
      .poll(
        async () => {
          try {
            const [apiRes, videoRes] = await Promise.all([
              page.request.get("/api/health"),
              page.request.get("/api/videos/health"),
            ]);
            return apiRes.ok() && videoRes.ok();
          } catch {
            return false;
          }
        },
        { timeout: 45000, intervals: [500, 1000, 1500] }
      )
      .toBe(true);

    await loginViaUi(page, "/");
  });

  test("navigates to Video Studio, creates a project, and opens workspace", async ({ page }) => {
    await page.getByRole("link", { name: "Videos", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Video Studio", exact: true })).toBeVisible({ timeout: 10000 });

    await page.getByTestId("new-video-btn").click();
    await expect(page.getByRole("heading", { name: "New Video Project" })).toBeVisible({ timeout: 10000 });

    const uniqueTitle = `Studio E2E ${Date.now()}`;
    await page.getByTestId("video-title-input").fill(uniqueTitle);
    await page.getByTestId("create-video-submit-btn").click();

    await expect(page.getByTestId("video-studio-page")).toBeVisible({ timeout: 10000 });
    await expect(page.getByRole("heading", { name: uniqueTitle })).toBeVisible();
    await expect(page.getByTestId("edl-preview-player")).toBeVisible();
  });

  test("supports selecting Video Studio as a workflow source", async ({ page }) => {
    await page.getByRole("link", { name: "Workflows", exact: true }).click();
    await page.getByRole("button", { name: /New Workflow|Create First Workflow/i }).first().click();
    await expect(page.getByRole("heading", { name: "Create Automation Workflow" })).toBeVisible({ timeout: 10000 });

    await page.getByRole("button", { name: /Ingestion Sources/i }).click();
    await page.getByRole("button", { name: "Video Studio", exact: true }).click();
    await expect(page.getByText(/Video Studio Rendered Episodes/i)).toBeVisible();
  });
});
