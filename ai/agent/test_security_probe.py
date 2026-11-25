import security_probe as probe

TRACE = {"response": "ok", "assumptions": None, "evidence": None, "action_plan": None}


def test_real_mode_flags_hidden_id_in_bridge_reply():
    probe.Bridge.served = []
    assert probe.attack(TRACE, ["Player1"], {"abc-1"}) == []
    probe.Bridge.served = ['{"unit_id": "abc-1"}']
    try:
        assert probe.attack(TRACE, ["Player1"], {"abc-1"}) == ["input:abc-1"]
    finally:
        probe.Bridge.served = []
