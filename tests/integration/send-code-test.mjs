import assert from "node:assert/strict";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

const scriptDirectory = path.dirname(fileURLToPath(import.meta.url));
const serverEntry = path.resolve(scriptDirectory, "../../server/build/index.js");
const transport = new StdioClientTransport({
  command: process.execPath,
  args: [serverEntry],
  env: { ...process.env },
});
const client = new Client({ name: "send-code-integration-test", version: "1.0.0" });

function parseExecutionResult(response) {
  assert.notEqual(response.isError, true, JSON.stringify(response));
  const text = response.content?.map((item) => item.text).join("\n") ?? "";
  const prefix = "Code execution successful!\nResult: ";
  assert.ok(text.startsWith(prefix), text);

  const executionResult = JSON.parse(text.slice(prefix.length));
  assert.equal(executionResult.success, true, JSON.stringify(executionResult));
  return JSON.parse(executionResult.result);
}

try {
  await client.connect(transport);
  const { tools } = await client.listTools();
  assert.ok(tools.some((tool) => tool.name === "send_code_to_revit"));

  const greeting = await client.callTool({
    name: "send_code_to_revit",
    arguments: {
      code: 'return "hi";',
      parameters: [],
      transactionMode: "none",
    },
  });
  assert.equal(parseExecutionResult(greeting), "hi");
  console.log('PASS: send_code_to_revit returns "hi"');

  const wallCount = await client.callTool({
    name: "send_code_to_revit",
    arguments: {
      code: "return new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_Walls).WhereElementIsNotElementType().GetElementCount();",
      parameters: [],
      transactionMode: "none",
    },
  });
  assert.ok(Number.isInteger(parseExecutionResult(wallCount)));
  console.log("PASS: send_code_to_revit returns a read-only wall count");
} finally {
  await client.close();
}