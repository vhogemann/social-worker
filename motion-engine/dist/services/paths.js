import path from "node:path";
export class PathSecurityError extends Error {
    constructor(message) {
        super(message);
        this.name = "PathSecurityError";
    }
}
export function getVideosRoot() {
    return path.resolve(process.env.VIDEOS_DIR || "/videos");
}
export function resolveSafeVideoPath(relativePath) {
    const root = getVideosRoot();
    const normalized = relativePath.trim().replace(/^\/+/, "");
    if (!normalized || normalized.includes("\0")) {
        throw new PathSecurityError("Invalid relative media path.");
    }
    const resolved = path.resolve(root, normalized);
    if (resolved !== root && !resolved.startsWith(root + path.sep)) {
        throw new PathSecurityError("Path traversal outside VIDEOS_DIR is forbidden.");
    }
    return resolved;
}
