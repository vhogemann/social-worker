import { buildApp } from "./app.js";
const port = Number.parseInt(process.env.PORT || "8000", 10);
const host = process.env.HOST || "0.0.0.0";
const app = buildApp();
app.listen({ port, host }).catch((err) => {
    app.log.error(err);
    process.exit(1);
});
