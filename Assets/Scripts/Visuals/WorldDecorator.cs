using UnityEngine;

/// <summary>
/// WorldDecorator: Transforms low-poly prototype cubes into stylized Age of Empires medieval architecture,
/// terrain accents, resource nodes, and attaches overhead health bars to all game entities.
/// </summary>
public class WorldDecorator : MonoBehaviour
{
    public static WorldDecorator Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        DecorateAllEntities();
    }

    public void DecorateAllEntities()
    {
        // 1. Decorate Buildings
        Building[] buildings = FindObjectsByType<Building>();
        foreach (var b in buildings)
        {
            DecorateBuilding(b);
        }

        // 2. Decorate Units
        Unit[] units = FindObjectsByType<Unit>();
        foreach (var u in units)
        {
            DecorateUnit(u);
        }

        // 3. Decorate Resource Nodes
        ResourceNode[] resources = FindObjectsByType<ResourceNode>();
        foreach (var r in resources)
        {
            DecorateResourceNode(r);
        }

        // 4. Decorate Ground Terrain
        DecorateTerrain();
    }

    public void DecorateBuilding(Building building)
    {
        if (building == null || building.transform.Find("AoE_Decoration") != null) return;

        // Attach Overhead Health Bar
        if (building.GetComponentInChildren<WorldHealthBar>() == null)
        {
            var hb = building.gameObject.AddComponent<WorldHealthBar>();
            hb.Initialize(building);
        }

        GameObject decorRoot = new GameObject("AoE_Decoration");
        decorRoot.transform.SetParent(building.transform, false);

        Color teamColor = (building.teamId == "Player1") ? new Color(0.12f, 0.45f, 0.85f) : new Color(0.85f, 0.2f, 0.2f);
        Color stoneColor = new Color(0.42f, 0.44f, 0.48f);
        Color roofColor = (building.teamId == "Player1") ? new Color(0.18f, 0.3f, 0.55f) : new Color(0.55f, 0.2f, 0.2f);
        Color woodColor = new Color(0.35f, 0.22f, 0.12f);

        if (building is TownCenter)
        {
            // Town Center: Grand Keep with pitched roof and team banner
            // A. Pitched Roof
            GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            roof.name = "TC_Roof";
            roof.transform.SetParent(decorRoot.transform, false);
            roof.transform.localPosition = new Vector3(0, 1.3f, 0);
            roof.transform.localScale = new Vector3(1.1f, 0.5f, 1.1f);
            roof.transform.localRotation = Quaternion.Euler(0, 45, 0);
            roof.GetComponent<Renderer>().material = CreateColorMaterial(roofColor);
            Destroy(roof.GetComponent<Collider>());

            // B. Turrets at corners
            float[] offsets = new float[] { -0.45f, 0.45f };
            foreach (var ox in offsets)
            {
                foreach (var oz in offsets)
                {
                    GameObject turret = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    turret.name = "TC_Turret";
                    turret.transform.SetParent(decorRoot.transform, false);
                    turret.transform.localPosition = new Vector3(ox, 1.1f, oz);
                    turret.transform.localScale = new Vector3(0.25f, 0.7f, 0.25f);
                    turret.GetComponent<Renderer>().material = CreateColorMaterial(stoneColor);
                    Destroy(turret.GetComponent<Collider>());
                }
            }

            // C. Central Flag Pole & Banner
            GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "TC_FlagPole";
            pole.transform.SetParent(decorRoot.transform, false);
            pole.transform.localPosition = new Vector3(0, 2.0f, 0);
            pole.transform.localScale = new Vector3(0.05f, 0.8f, 0.05f);
            pole.GetComponent<Renderer>().material = CreateColorMaterial(woodColor);
            Destroy(pole.GetComponent<Collider>());

            GameObject banner = GameObject.CreatePrimitive(PrimitiveType.Cube);
            banner.name = "TC_Banner";
            banner.transform.SetParent(decorRoot.transform, false);
            banner.transform.localPosition = new Vector3(0.2f, 2.4f, 0);
            banner.transform.localScale = new Vector3(0.4f, 0.3f, 0.04f);
            banner.GetComponent<Renderer>().material = CreateColorMaterial(teamColor);
            Destroy(banner.GetComponent<Collider>());
        }
        else
        {
            // Generic Military Building / Barracks: Timber lodge with slanted roof
            GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.name = "Building_Roof";
            roof.transform.SetParent(decorRoot.transform, false);
            roof.transform.localPosition = new Vector3(0, 1.2f, 0);
            roof.transform.localScale = new Vector3(1.1f, 0.4f, 1.1f);
            roof.transform.localRotation = Quaternion.Euler(0, 0, 15f);
            roof.GetComponent<Renderer>().material = CreateColorMaterial(roofColor);
            Destroy(roof.GetComponent<Collider>());
        }
    }

    public void DecorateUnit(Unit unit)
    {
        if (unit == null || unit.transform.Find("AoE_UnitDecoration") != null) return;

        // Attach Overhead Health Bar
        if (unit.GetComponentInChildren<WorldHealthBar>() == null)
        {
            var hb = unit.gameObject.AddComponent<WorldHealthBar>();
            hb.Initialize(unit);
        }

        GameObject decorRoot = new GameObject("AoE_UnitDecoration");
        decorRoot.transform.SetParent(unit.transform, false);

        Color teamColor = (unit.teamId == "Player1") ? new Color(0.12f, 0.45f, 0.85f) : new Color(0.85f, 0.2f, 0.2f);
        Color steelColor = new Color(0.75f, 0.78f, 0.82f);
        Color woodColor = new Color(0.45f, 0.28f, 0.15f);

        // A. Helmet / Crest on head
        GameObject helm = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        helm.name = "Unit_Helmet";
        helm.transform.SetParent(decorRoot.transform, false);
        helm.transform.localPosition = new Vector3(0, 0.95f, 0);
        helm.transform.localScale = new Vector3(0.6f, 0.4f, 0.6f);
        helm.GetComponent<Renderer>().material = CreateColorMaterial(steelColor);
        Destroy(helm.GetComponent<Collider>());

        // B. Team color shoulder mantle
        GameObject mantle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        mantle.name = "Unit_Mantle";
        mantle.transform.SetParent(decorRoot.transform, false);
        mantle.transform.localPosition = new Vector3(0, 0.55f, 0);
        mantle.transform.localScale = new Vector3(0.7f, 0.15f, 0.7f);
        mantle.GetComponent<Renderer>().material = CreateColorMaterial(teamColor);
        Destroy(mantle.GetComponent<Collider>());

        // C. Distinct Weaponry
        if (unit.unitType == UnitType.Spearman)
        {
            GameObject spear = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spear.name = "Spearman_Spear";
            spear.transform.SetParent(decorRoot.transform, false);
            spear.transform.localPosition = new Vector3(0.4f, 0.6f, 0.2f);
            spear.transform.localScale = new Vector3(0.04f, 1.4f, 0.04f);
            spear.transform.localRotation = Quaternion.Euler(15f, 0, 0);
            spear.GetComponent<Renderer>().material = CreateColorMaterial(woodColor);
            Destroy(spear.GetComponent<Collider>());

            GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tip.name = "Spear_Tip";
            tip.transform.SetParent(spear.transform, false);
            tip.transform.localPosition = new Vector3(0, 1.1f, 0);
            tip.transform.localScale = new Vector3(2.5f, 0.3f, 2.5f);
            tip.GetComponent<Renderer>().material = CreateColorMaterial(steelColor);
            Destroy(tip.GetComponent<Collider>());
        }
        else if (unit.unitType == UnitType.Cavalry)
        {
            // Cavalry: Feudal Knight Lance & Team Shield
            GameObject shield = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shield.name = "Knight_Shield";
            shield.transform.SetParent(decorRoot.transform, false);
            shield.transform.localPosition = new Vector3(-0.45f, 0.55f, 0.1f);
            shield.transform.localScale = new Vector3(0.08f, 0.65f, 0.38f);
            shield.GetComponent<Renderer>().material = CreateColorMaterial(teamColor);
            Destroy(shield.GetComponent<Collider>());

            GameObject lance = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lance.name = "Knight_Lance";
            lance.transform.SetParent(decorRoot.transform, false);
            lance.transform.localPosition = new Vector3(0.45f, 0.75f, 0.35f);
            lance.transform.localScale = new Vector3(0.05f, 1.7f, 0.05f);
            lance.transform.localRotation = Quaternion.Euler(25f, 0, 0);
            lance.GetComponent<Renderer>().material = CreateColorMaterial(steelColor);
            Destroy(lance.GetComponent<Collider>());

            // Horse Steed Base under the rider
            GameObject steed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            steed.name = "Knight_Steed";
            steed.transform.SetParent(decorRoot.transform, false);
            steed.transform.localPosition = new Vector3(0, -0.45f, 0.1f);
            steed.transform.localScale = new Vector3(0.6f, 0.5f, 1.2f);
            steed.GetComponent<Renderer>().material = CreateColorMaterial(new Color(0.35f, 0.22f, 0.12f)); // Chestnut horse brown
            Destroy(steed.GetComponent<Collider>());
        }
        else if (unit.unitType == UnitType.Archer)
        {
            // Archer: Longbow & Quiver
            GameObject bow = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            bow.name = "Archer_Bow";
            bow.transform.SetParent(decorRoot.transform, false);
            bow.transform.localPosition = new Vector3(0.4f, 0.55f, 0.2f);
            bow.transform.localScale = new Vector3(0.04f, 1.0f, 0.04f);
            bow.transform.localRotation = Quaternion.Euler(20f, 0, -15f);
            bow.GetComponent<Renderer>().material = CreateColorMaterial(woodColor);
            Destroy(bow.GetComponent<Collider>());

            GameObject quiver = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            quiver.name = "Archer_Quiver";
            quiver.transform.SetParent(decorRoot.transform, false);
            quiver.transform.localPosition = new Vector3(0f, 0.55f, -0.32f);
            quiver.transform.localScale = new Vector3(0.12f, 0.55f, 0.12f);
            quiver.transform.localRotation = Quaternion.Euler(-25f, 0, 0);
            quiver.GetComponent<Renderer>().material = CreateColorMaterial(woodColor);
            Destroy(quiver.GetComponent<Collider>());
        }
        else if (unit.unitType == UnitType.NumericAdept)
        {
            // Numeric Adept: Mystic Math Staff with Glowing Orb
            GameObject staff = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            staff.name = "Adept_Staff";
            staff.transform.SetParent(decorRoot.transform, false);
            staff.transform.localPosition = new Vector3(0.4f, 0.7f, 0.2f);
            staff.transform.localScale = new Vector3(0.04f, 1.5f, 0.04f);
            staff.GetComponent<Renderer>().material = CreateColorMaterial(woodColor);
            Destroy(staff.GetComponent<Collider>());

            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "Adept_Orb";
            orb.transform.SetParent(staff.transform, false);
            orb.transform.localPosition = new Vector3(0, 1.05f, 0);
            orb.transform.localScale = new Vector3(3.0f, 0.25f, 3.0f);
            orb.GetComponent<Renderer>().material = CreateColorMaterial(new Color(0.65f, 0.2f, 0.95f));
            Destroy(orb.GetComponent<Collider>());
        }
        else if (unit.unitType == UnitType.Siege)
        {
            // Siege: Heavy Armored Carriage Frame
            GameObject chassis = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chassis.name = "Siege_Chassis";
            chassis.transform.SetParent(decorRoot.transform, false);
            chassis.transform.localPosition = new Vector3(0, -0.2f, 0);
            chassis.transform.localScale = new Vector3(1.2f, 0.4f, 1.4f);
            chassis.GetComponent<Renderer>().material = CreateColorMaterial(woodColor);
            Destroy(chassis.GetComponent<Collider>());
        }
        else if (unit.unitType == UnitType.Worker)
        {
            // Worker carries a pickaxe/basket
            GameObject tool = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tool.name = "Worker_Basket";
            tool.transform.SetParent(decorRoot.transform, false);
            tool.transform.localPosition = new Vector3(0, 0.3f, -0.4f);
            tool.transform.localScale = new Vector3(0.4f, 0.4f, 0.3f);
            tool.GetComponent<Renderer>().material = CreateColorMaterial(woodColor);
            Destroy(tool.GetComponent<Collider>());
        }
    }

    public void DecorateResourceNode(ResourceNode resNode)
    {
        if (resNode == null || resNode.transform.Find("AoE_ResDecoration") != null) return;

        // Hide primitive base mesh renderer so our stylized models shine
        var baseRend = resNode.GetComponent<Renderer>();
        if (baseRend != null) baseRend.enabled = false;

        GameObject decorRoot = new GameObject("AoE_ResDecoration");
        decorRoot.transform.SetParent(resNode.transform, false);

        if (resNode.resourceType == ResourceType.Wood)
        {
            // Forest Grove: Cluster of 3 stylized Pine Trees
            Vector3[] treeOffsets = new Vector3[]
            {
                new Vector3(0, 0, 0),
                new Vector3(-0.4f, 0, 0.4f),
                new Vector3(0.45f, 0, -0.3f)
            };

            Color trunkColor = new Color(0.32f, 0.20f, 0.10f);
            Color needleColor = new Color(0.12f, 0.45f, 0.18f);

            foreach (var offset in treeOffsets)
            {
                GameObject tree = new GameObject("PineTree");
                tree.transform.SetParent(decorRoot.transform, false);
                tree.transform.localPosition = offset;

                // Trunk
                GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                trunk.transform.SetParent(tree.transform, false);
                trunk.transform.localPosition = new Vector3(0, 0.4f, 0);
                trunk.transform.localScale = new Vector3(0.18f, 0.4f, 0.18f);
                trunk.GetComponent<Renderer>().material = CreateColorMaterial(trunkColor);
                Destroy(trunk.GetComponent<Collider>());

                // Foliage layer 1 (Lower)
                GameObject fol1 = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                fol1.transform.SetParent(tree.transform, false);
                fol1.transform.localPosition = new Vector3(0, 0.85f, 0);
                fol1.transform.localScale = new Vector3(0.7f, 0.35f, 0.7f);
                fol1.GetComponent<Renderer>().material = CreateColorMaterial(needleColor);
                Destroy(fol1.GetComponent<Collider>());

                // Foliage layer 2 (Upper)
                GameObject fol2 = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                fol2.transform.SetParent(tree.transform, false);
                fol2.transform.localPosition = new Vector3(0, 1.25f, 0);
                fol2.transform.localScale = new Vector3(0.5f, 0.35f, 0.5f);
                fol2.GetComponent<Renderer>().material = CreateColorMaterial(new Color(0.15f, 0.55f, 0.22f));
                Destroy(fol2.GetComponent<Collider>());
            }
        }
        else if (resNode.resourceType == ResourceType.Gold)
        {
            // Aurum Gold Mine: Cluster of faceted gold crystal prisms
            Color goldColor = new Color(1f, 0.85f, 0.15f);
            Color rockColor = new Color(0.35f, 0.32f, 0.28f);

            // Central rock
            GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.transform.SetParent(decorRoot.transform, false);
            rock.transform.localPosition = new Vector3(0, 0.3f, 0);
            rock.transform.localScale = new Vector3(1.2f, 0.6f, 1.2f);
            rock.GetComponent<Renderer>().material = CreateColorMaterial(rockColor);
            Destroy(rock.GetComponent<Collider>());

            // 4 Gold Crystal Prisms
            Vector3[] prismPos = new Vector3[]
            {
                new Vector3(-0.25f, 0.55f, -0.2f),
                new Vector3(0.3f, 0.65f, 0.25f),
                new Vector3(-0.1f, 0.75f, 0.3f),
                new Vector3(0.2f, 0.5f, -0.3f)
            };
            Vector3[] prismRot = new Vector3[]
            {
                new Vector3(15, 20, 10),
                new Vector3(-20, 45, 15),
                new Vector3(10, -30, -15),
                new Vector3(-15, 10, 20)
            };

            for (int i = 0; i < prismPos.Length; i++)
            {
                GameObject prism = GameObject.CreatePrimitive(PrimitiveType.Cube);
                prism.name = $"GoldPrism_{i}";
                prism.transform.SetParent(decorRoot.transform, false);
                prism.transform.localPosition = prismPos[i];
                prism.transform.localRotation = Quaternion.Euler(prismRot[i]);
                prism.transform.localScale = new Vector3(0.35f, 0.65f, 0.35f);
                prism.GetComponent<Renderer>().material = CreateColorMaterial(goldColor);
                Destroy(prism.GetComponent<Collider>());
            }
        }
        else if (resNode.resourceType == ResourceType.Food)
        {
            // Farmland: Wheat field with golden harvest shocks
            Color soilColor = new Color(0.38f, 0.24f, 0.12f);
            Color wheatColor = new Color(0.95f, 0.80f, 0.25f);

            GameObject plot = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plot.transform.SetParent(decorRoot.transform, false);
            plot.transform.localPosition = new Vector3(0, 0.05f, 0);
            plot.transform.localScale = new Vector3(1.6f, 0.1f, 1.6f);
            plot.GetComponent<Renderer>().material = CreateColorMaterial(soilColor);
            Destroy(plot.GetComponent<Collider>());

            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    GameObject wheat = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    wheat.transform.SetParent(decorRoot.transform, false);
                    wheat.transform.localPosition = new Vector3(x * 0.45f, 0.35f, z * 0.45f);
                    wheat.transform.localScale = new Vector3(0.18f, 0.35f, 0.18f);
                    wheat.GetComponent<Renderer>().material = CreateColorMaterial(wheatColor);
                    Destroy(wheat.GetComponent<Collider>());
                }
            }
        }
    }

    private void DecorateTerrain()
    {
        // Add stone trail or center obelisk at Contested Center (0, 0)
        GameObject centerObelisk = GameObject.Find("Center_Obelisk");
        if (centerObelisk == null)
        {
            centerObelisk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            centerObelisk.name = "Center_Obelisk";
            centerObelisk.transform.position = new Vector3(0, 1.5f, 0);
            centerObelisk.transform.localScale = new Vector3(0.8f, 1.5f, 0.8f);
            centerObelisk.GetComponent<Renderer>().material = CreateColorMaterial(new Color(0.55f, 0.25f, 0.85f)); // Arcane Purple

            if (centerObelisk.GetComponent<ArithmeticObelisk>() == null)
            {
                centerObelisk.AddComponent<ArithmeticObelisk>();
            }

            // Glowing crown rune
            GameObject rune = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rune.name = "Arithmetic_Rune";
            rune.transform.SetParent(centerObelisk.transform, false);
            rune.transform.localPosition = new Vector3(0, 1.2f, 0);
            rune.transform.localScale = new Vector3(0.4f, 0.4f, 0.4f);
            rune.transform.localRotation = Quaternion.Euler(45, 45, 45);
            rune.GetComponent<Renderer>().material = CreateColorMaterial(new Color(0.85f, 0.6f, 1f));
            Destroy(rune.GetComponent<Collider>());
        }
    }

    private Material CreateColorMaterial(Color col)
    {
        Material baseMat = Resources.Load<Material>("DefaultOpaque");
        Material mat;
        if (baseMat != null)
        {
            mat = new Material(baseMat);
        }
        else
        {
            Shader shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            mat = (shader != null) ? new Material(shader) : new Material(Shader.Find("Hidden/InternalErrorShader"));
        }
        mat.color = col;
        mat.renderQueue = 2000; // Standard Opaque Geometry Queue
        return mat;
    }
}
