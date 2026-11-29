# A7 K2: force one correction round on real Gemini free tier (structured output, first answer rejected once).
import asyncio, sys
sys.path.insert(0, "ai/agent")
import agent_runner as ar
from pydantic import BaseModel
from pydantic_ai import Agent, ModelRetry
class Pick(BaseModel):
    posture: str
seen = []
agent = Agent(ar._paid_model(), output_type=Pick, retries=2, defer_model_check=True,
              instructions="Pick a posture name for an RTS bot.")
@agent.output_validator
def once(out: Pick) -> Pick:
    seen.append(out.posture)
    if len(seen) == 1:
        raise ModelRetry("Wrong: posture must be exactly 'Defend'. Answer again.")
    return out
r = asyncio.run(agent.run("Which posture?"))
print("provider", ar.DEV_PROVIDER, "model", ar.MODEL_NAME, "answers", seen, "final", r.output.posture,
      "requests", r.usage.requests)
