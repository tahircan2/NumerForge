"""Local provider stand-in for the Windows -aigatewayoutage development check."""

import argparse
import os
import time


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("interrupt", "recover"))
    args = parser.parse_args()
    os.environ["OPENAI_API_KEY"] = "local-fixture"
    os.environ["OPENAI_BASE_URL"] = "http://127.0.0.1:1/v1"

    import agent_server

    def reply(query, session_id, conversation_id, ticket, on_partial):
        print(f"FIXTURE_REQUEST {conversation_id}", flush=True)
        if args.mode == "interrupt":
            time.sleep(120)
        return {"kind": "answer", "response": "Gateway recovered"}

    agent_server.run_agent_traced = reply
    agent_server.run_server()


if __name__ == "__main__":
    main()
