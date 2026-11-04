"""Local provider stand-in for the Windows -aigatewayoutage development check."""

import argparse
import os
import time


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("interrupt", "recover", "followup"))
    args = parser.parse_args()
    os.environ["OPENAI_API_KEY"] = "local-fixture"
    os.environ["OPENAI_BASE_URL"] = "http://127.0.0.1:1/v1"

    import agent_server

    def reply(query, session_id, conversation_id, ticket, on_partial):
        print(f"FIXTURE_REQUEST {conversation_id} {session_id}", flush=True)
        if args.mode == "interrupt":
            time.sleep(120)
        if args.mode == "followup":
            if query == "Why this plan?":
                return {"kind": "answer", "response": "Fixture explanation"}
            if query == "Hold question":
                time.sleep(4)
                return {"kind": "answer", "response": "Cancelled fixture reply"}
            if query == "Second draft":
                return {"kind": "answer", "response": "Draft fixture reply"}
            counts = {"Plan one Worker": 1, "Change to two Workers": 2}
            return {
                "kind": "plan", "response": "Fixture proposal", "snapshot_version": 1,
                "action_plan": {"summary": "Fixture proposal", "confidence": 0.5, "actions": [
                    {"action_type": "TRAIN_UNIT", "unit_type": "Worker", "count": counts[query], "reason": "Fixture reason"}
                ]},
                "validation": {"all_valid": True, "results": [{"valid": True}]},
            }
        return {"kind": "answer", "response": "Gateway recovered"}

    agent_server.run_agent_traced = reply
    if args.mode == "followup":
        agent_server.cancel_question = lambda player, ticket: True
    agent_server.run_server()


if __name__ == "__main__":
    main()
