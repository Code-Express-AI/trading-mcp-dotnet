# Defense in depth

This is the guide for the *Defense in depth* chapter of the video. <!-- Add the link with the chapter's timestamp once the video is published. -->

The AI will be fooled one day, so it's never the only guard. When one layer fails, the next one holds. That's defense in depth, one of five principles of cybersecurity this project is built on. Thanks to Jeff Crume for the five.

| Principle | What it means | Where you see it here |
|---|---|---|
| Least privilege | Nobody gets more than they need | The server's login can only run its procedures, and each caller sees only their own clients ([Least privilege](060-least-privilege.md)) |
| KISS | Complexity is the enemy of security | Fixed tools, and the AI never writes SQL ([Build a tool](050-build-a-tool.md)) |
| Secure by design | The rules come before the code | The skill says what's never allowed before the AI writes a line ([Build a tool](050-build-a-tool.md)) |
| Defense in depth | Layers that each hold if the one above fails | A poisoned note fools the model, and the server and the database still refuse; on Azure, the web's ordinary checks stack up ([Azure](110-azure-deployment.md)) |
| Separation of duties | Two keys for one door | A caller is a Trader or Compliance, never both ([Entra ID](120-entra-id.md)) |
