# MCP Tool Schemas — NumerForge

Generated from the running server's `list_tools` (`ai/mcp-server/server.py`, MCP stdio). Tools only inspect,
retrieve or estimate; none executes gameplay. The session (Player1/Player2) comes from the gateway request
(`_meta`), never from tool arguments or model output.

## `get_player_resources`

Get own economy: wood, food, gold, number_essence, population, age. Does NOT reveal opponent resources.

Input schema:

```json
{
  "properties": {},
  "title": "tool_get_player_resourcesArguments",
  "type": "object"
}
```

Output schema:

```json
{
  "properties": {
    "wood": {
      "title": "Wood",
      "type": "integer"
    },
    "food": {
      "title": "Food",
      "type": "integer"
    },
    "gold": {
      "title": "Gold",
      "type": "integer"
    },
    "number_essence": {
      "title": "Number Essence",
      "type": "integer"
    },
    "current_population": {
      "title": "Current Population",
      "type": "integer"
    },
    "max_population": {
      "title": "Max Population",
      "type": "integer"
    },
    "current_age": {
      "title": "Current Age",
      "type": "integer"
    },
    "source": {
      "title": "Source",
      "type": "string"
    }
  },
  "required": [
    "wood",
    "food",
    "gold",
    "number_essence",
    "current_population",
    "max_population",
    "current_age",
    "source"
  ],
  "title": "PlayerResources",
  "type": "object"
}
```

## `get_army_status`

Get own unit counts by type and own units ({unit_id, unit_type, health, max_health, tile}).
Use a unit_id from here as target_unit_id for friendly operations (ADD/MULTIPLY/POWER).

Input schema:

```json
{
  "properties": {},
  "title": "tool_get_army_statusArguments",
  "type": "object"
}
```

Output schema:

```json
{
  "$defs": {
    "OwnUnit": {
      "properties": {
        "unit_id": {
          "title": "Unit Id",
          "type": "string"
        },
        "unit_type": {
          "title": "Unit Type",
          "type": "string"
        },
        "health": {
          "title": "Health",
          "type": "number"
        },
        "max_health": {
          "title": "Max Health",
          "type": "number"
        },
        "tile": {
          "$ref": "#/$defs/Tile"
        }
      },
      "required": [
        "unit_id",
        "unit_type",
        "health",
        "max_health",
        "tile"
      ],
      "title": "OwnUnit",
      "type": "object"
    },
    "Tile": {
      "properties": {
        "x": {
          "title": "X",
          "type": "integer"
        },
        "y": {
          "title": "Y",
          "type": "integer"
        }
      },
      "required": [
        "x",
        "y"
      ],
      "title": "Tile",
      "type": "object"
    }
  },
  "properties": {
    "spearman": {
      "title": "Spearman",
      "type": "integer"
    },
    "archer": {
      "title": "Archer",
      "type": "integer"
    },
    "cavalry": {
      "title": "Cavalry",
      "type": "integer"
    },
    "siege": {
      "title": "Siege",
      "type": "integer"
    },
    "numeric_adept": {
      "title": "Numeric Adept",
      "type": "integer"
    },
    "worker": {
      "title": "Worker",
      "type": "integer"
    },
    "units": {
      "items": {
        "$ref": "#/$defs/OwnUnit"
      },
      "title": "Units",
      "type": "array"
    },
    "source": {
      "title": "Source",
      "type": "string"
    }
  },
  "required": [
    "spearman",
    "archer",
    "cavalry",
    "siege",
    "numeric_adept",
    "worker",
    "units",
    "source"
  ],
  "title": "ArmyStatus",
  "type": "object"
}
```

## `get_visible_enemies`

Get currently visible enemy units (fog-filtered by VisibilityService). Hidden enemies are never returned.
tile is the enemy's grid tile (usable as MOVE_GROUP target_tile); value is set only if revealed via MEASURE or combat.

Input schema:

```json
{
  "properties": {},
  "title": "tool_get_visible_enemiesArguments",
  "type": "object"
}
```

Output schema:

```json
{
  "$defs": {
    "Tile": {
      "properties": {
        "x": {
          "title": "X",
          "type": "integer"
        },
        "y": {
          "title": "Y",
          "type": "integer"
        }
      },
      "required": [
        "x",
        "y"
      ],
      "title": "Tile",
      "type": "object"
    },
    "VisibleEnemy": {
      "properties": {
        "unit_id": {
          "title": "Unit Id",
          "type": "string"
        },
        "unit_type": {
          "title": "Unit Type",
          "type": "string"
        },
        "zone": {
          "title": "Zone",
          "type": "string"
        },
        "position": {
          "items": {
            "type": "number"
          },
          "title": "Position",
          "type": "array"
        },
        "tile": {
          "anyOf": [
            {
              "$ref": "#/$defs/Tile"
            },
            {
              "type": "null"
            }
          ]
        },
        "health": {
          "title": "Health",
          "type": "number"
        },
        "max_health": {
          "title": "Max Health",
          "type": "number"
        },
        "value": {
          "anyOf": [
            {
              "type": "number"
            },
            {
              "type": "null"
            }
          ],
          "title": "Value"
        },
        "value_revealed": {
          "title": "Value Revealed",
          "type": "boolean"
        }
      },
      "required": [
        "unit_id",
        "unit_type",
        "zone",
        "position",
        "tile",
        "health",
        "max_health",
        "value",
        "value_revealed"
      ],
      "title": "VisibleEnemy",
      "type": "object"
    }
  },
  "properties": {
    "result": {
      "items": {
        "$ref": "#/$defs/VisibleEnemy"
      },
      "title": "Result",
      "type": "array"
    }
  },
  "required": [
    "result"
  ],
  "title": "tool_get_visible_enemiesOutput",
  "type": "object"
}
```

## `get_technology_status`

Get current age, researched technologies, and unlocked operations.

Input schema:

```json
{
  "properties": {},
  "title": "tool_get_technology_statusArguments",
  "type": "object"
}
```

Output schema:

```json
{
  "properties": {
    "current_age": {
      "title": "Current Age",
      "type": "integer"
    },
    "researched": {
      "items": {
        "type": "string"
      },
      "title": "Researched",
      "type": "array"
    },
    "unlocked_operations": {
      "items": {
        "type": "string"
      },
      "title": "Unlocked Operations",
      "type": "array"
    },
    "population_cap": {
      "title": "Population Cap",
      "type": "integer"
    },
    "source": {
      "title": "Source",
      "type": "string"
    }
  },
  "required": [
    "current_age",
    "researched",
    "unlocked_operations",
    "population_cap",
    "source"
  ],
  "title": "TechnologyStatus",
  "type": "object"
}
```

## `get_weather_forecast`

Get current weather in the Contested Center; next_weather only for an Observatory owner (else Unknown).

Input schema:

```json
{
  "properties": {},
  "title": "tool_get_weather_forecastArguments",
  "type": "object"
}
```

Output schema:

```json
{
  "properties": {
    "zone": {
      "title": "Zone",
      "type": "string"
    },
    "current_weather": {
      "title": "Current Weather",
      "type": "string"
    },
    "remaining_seconds": {
      "title": "Remaining Seconds",
      "type": "number"
    },
    "next_weather": {
      "title": "Next Weather",
      "type": "string"
    },
    "after_next_weather": {
      "title": "After Next Weather",
      "type": "string"
    },
    "forecast_available": {
      "title": "Forecast Available",
      "type": "boolean"
    },
    "source": {
      "title": "Source",
      "type": "string"
    }
  },
  "required": [
    "zone",
    "current_weather",
    "remaining_seconds",
    "next_weather",
    "after_next_weather",
    "forecast_available",
    "source"
  ],
  "title": "WeatherForecast",
  "type": "object"
}
```

## `estimate_plan_cost`

Estimate total resource cost and population impact of a proposed action list from the balance data.
affordable is null when live resources are unavailable (live_data false): affordability is then unknown.
Does NOT execute anything.

Input schema:

```json
{
  "$defs": {
    "PlanAction": {
      "properties": {
        "action_type": {
          "enum": [
            "TRAIN_UNIT",
            "BUILD",
            "MOVE_GROUP",
            "RESEARCH",
            "CAST_OPERATION"
          ],
          "title": "Action Type",
          "type": "string"
        },
        "unit_type": {
          "anyOf": [
            {
              "type": "string"
            },
            {
              "type": "null"
            }
          ],
          "default": null,
          "title": "Unit Type"
        },
        "count": {
          "anyOf": [
            {
              "maximum": 20,
              "minimum": 1,
              "type": "integer"
            },
            {
              "type": "null"
            }
          ],
          "default": null,
          "title": "Count"
        },
        "building_type": {
          "anyOf": [
            {
              "type": "string"
            },
            {
              "type": "null"
            }
          ],
          "default": null,
          "title": "Building Type"
        },
        "technology_id": {
          "anyOf": [
            {
              "type": "string"
            },
            {
              "type": "null"
            }
          ],
          "default": null,
          "title": "Technology Id"
        },
        "operation_type": {
          "anyOf": [
            {
              "type": "string"
            },
            {
              "type": "null"
            }
          ],
          "default": null,
          "title": "Operation Type"
        }
      },
      "required": [
        "action_type"
      ],
      "title": "PlanAction",
      "type": "object"
    }
  },
  "properties": {
    "actions": {
      "items": {
        "$ref": "#/$defs/PlanAction"
      },
      "maxItems": 20,
      "minItems": 1,
      "title": "Actions",
      "type": "array"
    }
  },
  "required": [
    "actions"
  ],
  "title": "tool_estimate_plan_costArguments",
  "type": "object"
}
```

Output schema:

```json
{
  "$defs": {
    "Shortage": {
      "properties": {
        "resource": {
          "title": "Resource",
          "type": "string"
        },
        "have": {
          "title": "Have",
          "type": "integer"
        },
        "need": {
          "title": "Need",
          "type": "integer"
        },
        "shortage": {
          "title": "Shortage",
          "type": "integer"
        }
      },
      "required": [
        "resource",
        "have",
        "need",
        "shortage"
      ],
      "title": "Shortage",
      "type": "object"
    }
  },
  "properties": {
    "total_cost": {
      "additionalProperties": {
        "type": "integer"
      },
      "title": "Total Cost",
      "type": "object"
    },
    "essence_cost": {
      "title": "Essence Cost",
      "type": "integer"
    },
    "pop_impact": {
      "title": "Pop Impact",
      "type": "integer"
    },
    "affordable": {
      "anyOf": [
        {
          "type": "boolean"
        },
        {
          "type": "null"
        }
      ],
      "title": "Affordable"
    },
    "live_data": {
      "title": "Live Data",
      "type": "boolean"
    },
    "live_data_error": {
      "anyOf": [
        {
          "type": "string"
        },
        {
          "type": "null"
        }
      ],
      "default": null,
      "title": "Live Data Error"
    },
    "shortages": {
      "items": {
        "$ref": "#/$defs/Shortage"
      },
      "title": "Shortages",
      "type": "array"
    },
    "errors": {
      "items": {
        "type": "string"
      },
      "title": "Errors",
      "type": "array"
    }
  },
  "required": [
    "total_cost",
    "essence_cost",
    "pop_impact",
    "affordable",
    "live_data",
    "shortages",
    "errors"
  ],
  "title": "PlanCost",
  "type": "object"
}
```

## `get_recent_events`

Get recent proactive alerts for this player (under attack, enemy near base, population cap near, Obelisk target, weather shift); fog-filtered.

Input schema:

```json
{
  "properties": {},
  "title": "tool_get_recent_eventsArguments",
  "type": "object"
}
```

Output schema:

```json
{
  "properties": {
    "result": {
      "items": {
        "additionalProperties": true,
        "type": "object"
      },
      "title": "Result",
      "type": "array"
    }
  },
  "required": [
    "result"
  ],
  "title": "tool_get_recent_eventsOutput",
  "type": "object"
}
```

## `get_build_sites`

Get valid BUILD target tiles near your own Town Center per building type (fog-filtered, checked with the
validator's placement rules), plus whether age/prerequisites/cost allow building now. Pass building_type to
filter. Use one returned tile as the BUILD action's target_tile.

Input schema:

```json
{
  "properties": {
    "building_type": {
      "anyOf": [
        {
          "maxLength": 40,
          "type": "string"
        },
        {
          "type": "null"
        }
      ],
      "default": null,
      "title": "Building Type"
    }
  },
  "title": "tool_get_build_sitesArguments",
  "type": "object"
}
```

Output schema:

```json
{
  "$defs": {
    "BuildSite": {
      "properties": {
        "building_type": {
          "title": "Building Type",
          "type": "string"
        },
        "can_start": {
          "title": "Can Start",
          "type": "boolean"
        },
        "reason": {
          "title": "Reason",
          "type": "string"
        },
        "tiles": {
          "items": {
            "$ref": "#/$defs/Tile"
          },
          "title": "Tiles",
          "type": "array"
        }
      },
      "required": [
        "building_type",
        "can_start",
        "reason",
        "tiles"
      ],
      "title": "BuildSite",
      "type": "object"
    },
    "Tile": {
      "properties": {
        "x": {
          "title": "X",
          "type": "integer"
        },
        "y": {
          "title": "Y",
          "type": "integer"
        }
      },
      "required": [
        "x",
        "y"
      ],
      "title": "Tile",
      "type": "object"
    }
  },
  "properties": {
    "build_sites": {
      "items": {
        "$ref": "#/$defs/BuildSite"
      },
      "title": "Build Sites",
      "type": "array"
    },
    "source": {
      "title": "Source",
      "type": "string"
    }
  },
  "required": [
    "build_sites",
    "source"
  ],
  "title": "BuildSites",
  "type": "object"
}
```

## `search_game_knowledge`

Search static game knowledge: unit stats, counters, building requirements, rules, weather.
Use for knowledge-only questions, not live state.

Input schema:

```json
{
  "properties": {
    "query": {
      "maxLength": 200,
      "minLength": 1,
      "title": "Query",
      "type": "string"
    },
    "top_k": {
      "default": 3,
      "maximum": 10,
      "minimum": 1,
      "title": "Top K",
      "type": "integer"
    }
  },
  "required": [
    "query"
  ],
  "title": "tool_search_game_knowledgeArguments",
  "type": "object"
}
```

Output schema:

```json
{
  "$defs": {
    "KnowledgeHit": {
      "properties": {
        "source_id": {
          "title": "Source Id",
          "type": "string"
        },
        "score": {
          "title": "Score",
          "type": "number"
        },
        "text": {
          "title": "Text",
          "type": "string"
        }
      },
      "required": [
        "source_id",
        "score",
        "text"
      ],
      "title": "KnowledgeHit",
      "type": "object"
    }
  },
  "properties": {
    "result": {
      "items": {
        "$ref": "#/$defs/KnowledgeHit"
      },
      "title": "Result",
      "type": "array"
    }
  },
  "required": [
    "result"
  ],
  "title": "tool_search_game_knowledgeOutput",
  "type": "object"
}
```
