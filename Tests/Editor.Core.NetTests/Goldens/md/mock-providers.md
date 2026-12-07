# Mock providers: instruction prompts and probes

AWB's two in-process mock providers, **Test (Mock)** (`test`, OpenAI wire) and **Test (Anthropic)**
(`test-anthropic`, Anthropic wire), answer two kinds of prompt:

- **Instruction prompts.** A message that holds `<|instruction_start|>…<|instruction_end|>` goes to
  LmDotnetTools' instruction-chain handler (`TestSseMessageHandler` / `AnthropicTestSseMessageHandler`).
  Use these to drive any part of AWB by hand.
- **Probes.** Anything else goes to AWB's scripted responder: the `[mock-*]` phrases below, or the
  default reply, "Mock response from in-process scripted SSE handler."

`InstructionChainRouter` decides on the **latest human text**: the newest user text that is not a loop
envelope (`<notification …>`, `<trigger>`, `<agent-message …>`, `<elapsed-time-notice>`). Tool results
and envelopes (sub-agent completion, todo digest, context discovery, Wait fires, agent messages,
elapsed-time notices) keep a running chain going. A new plain message goes back to the probes.

## Approval reviewer probes

The approval reviewer (#115) on a mock provider has no model to ask. Only with `ToolApprovals:MockReviewer` set
(test hosts; default off) it reads the request instead: `[mock-reviewer:allow]` or `[mock-reviewer:deny]` anywhere
in the command or path gives that answer. Without a probe, or with the option off, it is unsure and the person is asked.

## CLI mocks

`claude-mock`, `codex-mock` and `copilot-mock` run the real CLI against LmDotnetTools' `MockProviderHost`.
They take instruction prompts too (#50). The host routes the same way: an instruction prompt in the latest
human text goes to the chain handler; anything else gets the host's scenario (`LM_MOCK_SCENARIO`, default
`demo`). There are no `[mock-*]` probes on the CLI mocks. One exception on `codex-mock`: its Responses route
takes the newest user input that holds a prompt. A request that resends the whole history (not seen on a
normal Codex turn, which sends only the new message) keeps answering the old prompt.

Each CLI adds its own text around yours, and the host skips it: Claude Code puts `<system-reminder>` parts
before your message, and Copilot puts `<current_datetime>` in front of it.

| | `claude-mock` | `codex-mock` | `copilot-mock` |
| --- | --- | --- | --- |
| Wire | Anthropic messages | Responses over WebSocket | Chat completions |
| `tools_list` | the CLI's tools (`Read, WebFetch, WebSearch`) | built-ins plus AWB's tools as `mcp__sample_tools__<tool>` | built-ins (`powershell, view, …`) |
| Multi-step tool chains | work | fail after the first tool call (#94) | a step with text and a tool call fails (#94) |
| `system_prompt_echo` | only the first `system` block (Claude Code's billing header) | "No system prompt configured" (#94) | the CLI's whole system prompt |

On `codex-mock` a `tool_call` must name a tool the way Codex expects, so chain calls to AWB's tools don't
work yet (#94).

## Instruction prompt shape

```
<|instruction_start|>{"instruction_chain":[STEP, STEP, ...]}<|instruction_end|>
```

Each `STEP` is one assistant turn: `{"id":"…","id_message":"…","reasoning":{"length":N},"messages":[MESSAGE, ...]}`.
A step that mixes text and tool calls is still one turn on both providers.
Step N answers the request that follows N assistant turns. Once the chain runs out, the reply is a short completion text.

| Message | Produces |
| --- | --- |
| `{"text":"…"}` | Exactly that text |
| `{"text_message":{"length":N}}` | N words of filler text |
| `{"tool_call":[{"name":"Tool","args":{…}}]}` | One or more tool calls (any registered tool: `Agent`, `AskUserQuestion`, sandbox `Read`/`Write`/`Bash`, `Wait`, workflow tools, …). Args must satisfy the tool's schema: a call the tool rejects (for example `AskUserQuestion` without `context`) returns an error result, and the chain still moves to its next step |
| `{"tools_list":{}}` | Names of the tools the model was given |
| `{"tools_echo":{}}` | Names and descriptions of those tools |
| `{"tool_schema":{"name":"Tool"}}` | One tool's description and parameter schema |
| `{"system_prompt_echo":{}}` | The system prompt the model received |
| `{"request_headers_echo":{}}`, `{"request_params_echo":{}}`, `{"request_url_echo":{}}` | Request metadata |
| `{"text_with_citations":{…}}`, `{"server_tool_use":{…}}`, `{"server_tool_result":{…}}` | Anthropic-only content blocks |

## Examples

```
<|instruction_start|>{"instruction_chain":[{"id":"tools","messages":[{"tools_list":{}}]}]}<|instruction_end|>

<|instruction_start|>{"instruction_chain":[{"id":"verify","messages":[{"system_prompt_echo":{}},{"tools_list":{}}]}]}<|instruction_end|>

<|instruction_start|>{"instruction_chain":[{"id":"schema","messages":[{"tool_schema":{"name":"Agent"}}]}]}<|instruction_end|>

<|instruction_start|>{"instruction_chain":[{"id":"call","messages":[{"tool_call":[{"name":"calculate","args":{"a":3,"operation":"add","b":4}}]}]},{"id":"done","messages":[{"text":"Step two ran after the tool result."}]}]}<|instruction_end|>

<|instruction_start|>{"instruction_chain":[{"id":"ask","messages":[{"tool_call":[{"name":"AskUserQuestion","args":{"context":"Pick a letter for this test turn.","questions":[{"id":"q","prompt":"Pick one","options":[{"label":"A","value":"a"},{"label":"B","value":"b"}]}]}}]}]},{"id":"after","messages":[{"text":"Got the answer."}]}]}<|instruction_end|>
```

A sub-agent gets its own chain inside the `Agent` call's `prompt` (escape the inner JSON quotes):

```
<|instruction_start|>{"instruction_chain":[{"id":"parent","messages":[{"tool_call":[{"name":"Agent","args":{"subagent_type":"general-purpose","prompt":"<|instruction_start|>{\"instruction_chain\":[{\"id\":\"child\",\"messages\":[{\"text\":\"hi from the child\"}]}]}<|instruction_end|>"}}]}]},{"id":"wrap","messages":[{"text":"Parent done."}]}]}<|instruction_end|>
```

The full key list lives in LmDotnetTools `src/LmTestUtils/TestMode/InstructionChainParser.cs`.

**Invalid JSON gives filler text, not an error.** If the reply is unexpected ("lorem ipsum…", or your
own message echoed back), check the server log for the `InstructionChainParser` warning "Failed to
parse instruction chain JSON", which gives the byte position.

## Probes (no instruction prompt)

Test (Mock) only; Test (Anthropic) always gives the default reply. Put the phrase anywhere in the message.

- Tools: `[mock-tool:calculate]`, `[mock-tool:add-task]`, `[mock-tool:ask-user]`, `[mock-tool:spawn-agent]`, `[mock-tool:notify]`
- Sandbox: `[mock-tool:sandbox-write]`, `[mock-tool:sandbox-env]`, `[mock-tool:sandbox-skill]`
- Waits: `[mock-tool:wait-timer]`, `[mock-tool:wait-notify]`, `[mock-tool:wait-subagent]`, `[mock-tool:wait-file-tail]`, `[mock-tool:wait-process]`, `[mock-tool:wait-unknown]`
- Workflows: `[mock-tool:workflow]`, `[mock-tool:workflow-slow]`, `[mock-tool:workflow-ask]`, `[mock-tool:workflow-types]`, `[mock-tool:workflow-bad-provider]`
- Scenarios: `[mock-scenario:nested]`, `[mock-scenario:background]`
- Failures: `[mock-fail:once]` (the first request with this text fails, so the turn ends in a real provider error; later requests pass)
- Rendering: `[mock-render:mermaid]`, `[mock-render:plantuml]`, `[mock-render:richtext]`, `[mock-render:smiles]`, `[mock-render:workspace-link]`

Probes are defined in `DefaultMultiTurnAgentFactory.CreateOpenAiProviderAgent`, `ScriptedMockScenarios`,
`TriggerMockScripts` and `WorkflowMockScripts`. Tests: `MockInstructionChainTests`.
