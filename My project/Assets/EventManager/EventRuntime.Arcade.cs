using System;
using System.Collections.Generic;
using System.Globalization;
using Game;
using Misty;

/// <summary>
/// Tile movement (section 64a): `step &lt;n&gt; cells …` and `snap to grid` for arcade sheets
/// (Pacman, Snake) that hop cell to cell instead of walking continuously. Port-native — Flax
/// has no tile-step verb; the cell maths reuses the building grid's centring
/// (<see cref="ConstructionManager.SnapToGrid"/>) but the cell size resolves separately
/// (<see cref="ArcadeCellSize"/>) so building placement keeps its own `BuildGridSize` default.
/// </summary>
public partial class EventRuntime
{
    /// <summary>The arcade cell size in metres: this actor's `my CellSize` local, then the
    /// `GridSize` global, then the building grid's `BuildGridSize` global, then 1 m. A
    /// non-positive value at any level falls through to the next. Kept apart from
    /// `ConstructionManager.ResolveGridSize` so arcade tiles default to whole metres without
    /// moving the RTS building grid's 0.64 m default.</summary>
    public static double ArcadeCellSize(EventVariables variables, object actor)
    {
        if (variables != null && actor != null && variables.HasLocal(actor, "CellSize"))
        {
            double local = variables.GetLocal(actor, "CellSize").AsNumber();
            if (local > 0)
                return local;
        }
        if (variables != null && variables.HasGlobal("GridSize"))
        {
            double grid = variables.GetGlobal("GridSize").AsNumber();
            if (grid > 0)
                return grid;
        }
        if (variables != null && variables.HasGlobal(ConstructionManager.GridSizeVariable))
        {
            double built = variables.GetGlobal(ConstructionManager.GridSizeVariable).AsNumber();
            if (built > 0)
                return built;
        }
        return 1.0;
    }

    /// <summary>The grid cell a coordinate sits in: cells run (-inf,-1], [0,1), [1,2) … in
    /// units of the cell size, matching `SnapToGrid`'s centring.</summary>
    public static long CellIndexOf(double value, double size)
    {
        return size > 0 ? (long)Math.Floor(value / size) : 0;
    }

    public static double CellCenterOf(long cell, double size)
    {
        return (cell + 0.5) * size;
    }

    /// <summary>`step &lt;n&gt; cells [forward|back|left|right]` (64a): hop onto the centre of
    /// the cell `n` steps away in the facing-relative direction, and face that way. A
    /// `wall`-tagged actor on the target cell refuses the step (warned once) — the actor
    /// neither moves nor turns. Only the target cell is checked; a multi-cell step jumps.</summary>
    private void StepCells(EventContext context, ActionSpec spec)
    {
        GameObject go = context.Me;
        if (go == null)
            return;
        int cells = (int)Math.Round(spec.Number);
        if (cells <= 0)
            return;
        double size = ArcadeCellSize(context.Variables, go);

        // Facing quantized to its dominant axis, so a diagonal-facing actor still steps
        // cardinally; left/right are that facing's own left and right.
        Vector3 fwd = go.transform.forward;
        double fx = fwd.x;
        double fz = fwd.z;
        long faceX;
        long faceZ;
        if (Math.Abs(fz) >= Math.Abs(fx))
        {
            faceX = 0;
            faceZ = fz < 0 ? -1 : 1;
        }
        else
        {
            faceX = fx < 0 ? -1 : 1;
            faceZ = 0;
        }
        long rightX = faceZ;
        long rightZ = -faceX;
        long moveX;
        long moveZ;
        switch (spec.Dir)
        {
            case "back":
                moveX = -faceX;
                moveZ = -faceZ;
                break;
            case "left":
                moveX = -rightX;
                moveZ = -rightZ;
                break;
            case "right":
                moveX = rightX;
                moveZ = rightZ;
                break;
            default:
                moveX = faceX;
                moveZ = faceZ;
                break;
        }

        Vector3 pos = go.transform.position;
        long targetX = CellIndexOf(pos.x, size) + moveX * cells;
        long targetZ = CellIndexOf(pos.z, size) + moveZ * cells;
        foreach (object actor in World.Actors())
        {
            GameObject other = actor as GameObject;
            if (other == null || other == go || !World.HasTag(other, "wall"))
                continue;
            Vector3 wallPos = other.transform.position;
            if (CellIndexOf(wallPos.x, size) == targetX && CellIndexOf(wallPos.z, size) == targetZ)
            {
                WarnOnce("step-wall", "`step` refused — a `wall` actor already occupies that cell");
                return;
            }
        }

        go.transform.position = new Vector3(
            (float)CellCenterOf(targetX, size), pos.y, (float)CellCenterOf(targetZ, size));
        double yaw = Math.Atan2(moveX, moveZ) * 180.0 / Math.PI;
        go.transform.rotation = Quaternion.Euler(0f, (float)yaw, 0f);
        ClearWander(context.Sheet);
    }

    /// <summary>`snap to grid` (64a): settle this actor onto the centre of the cell it already
    /// stands in. No wall check and no facing change — a settle, not a step.</summary>
    private void SnapToGrid(EventContext context)
    {
        GameObject go = context.Me;
        if (go == null)
            return;
        double size = ArcadeCellSize(context.Variables, go);
        Vector3 pos = go.transform.position;
        go.transform.position = new Vector3(
            (float)ConstructionManager.SnapToGrid(pos.x, size), pos.y,
            (float)ConstructionManager.SnapToGrid(pos.z, size));
    }

    /// <summary>`explode cross &lt;n&gt;` (Bomberman blast): flame cells in the four grid
    /// directions from this actor's cell, &lt;c&gt;n&lt;/c&gt; cells each way (the qualifier counts
    /// cells, not metres). A `wall`-tagged actor stops a direction untouched; a crate (tag
    /// `crate`, or an actor named `Crate…`) takes the flame and stops it there; anyone else
    /// standing in a flame cell takes the `damage` message stamped with 1 — the plain radius
    /// blast stamps nothing, so `other's damage` reads the attacker's `damage` variable there,
    /// while here the number is the blast's own. The `Explosion` template clones once per flame
    /// cell, and the bomb removes itself at the end like the radius blast. Projectile sheets
    /// (`BulletSpeed`) are skipped, as the radius blast skips them.</summary>
    private void ExecuteBomberBlast(EventContext context, GameObject me, double blast)
    {
        int cells = (int)Math.Round(blast);
        if (cells <= 0)
            cells = 1;
        double size = ArcadeCellSize(context.Variables, me);
        Vector3 pos = me.transform.position;
        long cx = CellIndexOf(pos.x, size);
        long cz = CellIndexOf(pos.z, size);

        var walls = new System.Collections.Generic.HashSet<(long, long)>();
        var crates = new System.Collections.Generic.HashSet<(long, long)>();
        foreach (object actor in World.Actors())
        {
            GameObject go = actor as GameObject;
            if (go == null || go == me)
                continue;
            Vector3 p = go.transform.position;
            var cell = (CellIndexOf(p.x, size), CellIndexOf(p.z, size));
            if (World.HasTag(go, "wall"))
                walls.Add(cell);
            else if (World.HasTag(go, "crate") || NameMatchesThing(World.NameOf(go), "Crate"))
                crates.Add(cell);
        }

        var flame = new System.Collections.Generic.List<(long, long)> { (cx, cz) };
        var flameSet = new System.Collections.Generic.HashSet<(long, long)> { (cx, cz) };
        long[][] dirs = { new[] { 1L, 0L }, new[] { -1L, 0L }, new[] { 0L, 1L }, new[] { 0L, -1L } };
        foreach (long[] dir in dirs)
        {
            for (int step = 1; step <= cells; step++)
            {
                var cell = (cx + dir[0] * step, cz + dir[1] * step);
                if (walls.Contains(cell))
                    break;
                flame.Add(cell);
                flameSet.Add(cell);
                if (crates.Contains(cell))
                    break;
            }
        }

        GameObject template = GameObject.Find("Explosion");
        if (template != null)
        {
            foreach ((long fx, long fz) in flame)
            {
                var at = new Vector3((float)CellCenterOf(fx, size), pos.y, (float)CellCenterOf(fz, size));
                GameObject blastClone = Misty.Object.Instantiate(template, at, me.transform.rotation);
                MarkSpawnedRoot(blastClone, "Explosion", SaveSpawned.KindClone);
            }
        }
        EmitShotSound("explosion", pos);

        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance other = Sheets[s];
            if (!Alive(other) || other.Actor == null || other.Actor == me)
                continue;
            if (context.Sheet.Variables != null &&
                context.Sheet.Variables.HasLocal(other.Actor, "BulletSpeed"))
                continue;
            Vector3 p = other.Actor.transform.position;
            if (!flameSet.Contains((CellIndexOf(p.x, size), CellIndexOf(p.z, size))))
                continue;
            other.PushQueue.Enqueue(new PushSignal
            {
                Kind = TriggerKind.MessageArrives,
                Name = "damage",
                Other = me,
                DamageApplied = true,
                CarriedDamage = 1,
            });
        }

        Misty.Object.Destroy(me);
        spawnedRoots.Forget(me);
    }

    // ---- Task 65.1: grid/board queries ----

    /// <summary>The prefix a `count of &lt;thing&gt;` read carries in its variable name.</summary>
    public const string CountPrefix = "count of ";

    /// <summary>Clause words that end the thing name of a `count of &lt;thing&gt; …` read.</summary>
    public static bool IsCountStopWord(string word)
    {
        return word == "in" || word == "to" || word == "from" || word == "by" || word == "at" ||
               word == "and" || word == "is";
    }

    /// <summary>A single-character `+ - * /` word token, the arithmetic split in cell values.</summary>
    public static bool IsCellOperator(Token token)
    {
        return token != null && token.Type == TokenType.Word && token.Text.Length == 1 &&
               "+-*/".IndexOf(token.Text[0]) >= 0;
    }

    /// <summary>Splits `cell &lt;x&gt;,&lt;z&gt;` operands around the one comma. The comma may be
    /// attached to a token (`0,3`, `X,`) or stand alone (`0 , 3`), so every token is split on
    /// the comma first. False unless exactly one comma sits between two non-empty sides.</summary>
    public static bool TrySplitCellOperands(List<Token> words, int from, int toExclusive,
        out List<Token> left, out List<Token> right)
    {
        left = new List<Token>();
        right = new List<Token>();
        if (words == null || from < 0 || toExclusive > words.Count)
            return false;
        int commas = 0;
        bool afterComma = false;
        for (int i = from; i < toExclusive; i++)
        {
            Token token = words[i];
            string text = token.Text ?? "";
            if (text.IndexOf(',') < 0)
            {
                if (afterComma)
                    right.Add(token);
                else
                    left.Add(token);
                continue;
            }
            string[] pieces = text.Split(',');
            for (int p = 0; p < pieces.Length; p++)
            {
                if (p > 0)
                {
                    commas++;
                    afterComma = true;
                }
                string piece = pieces[p];
                if (piece.Length == 0)
                    continue;
                Token pieceToken;
                if (double.TryParse(piece, NumberStyles.Float, CultureInfo.InvariantCulture,
                        out double number))
                    pieceToken = new Token
                    {
                        Type = TokenType.Number, Text = piece, Number = number, Line = token.Line,
                    };
                else
                    pieceToken = new Token { Type = TokenType.Word, Text = piece, Line = token.Line };
                if (afterComma)
                    right.Add(pieceToken);
                else
                    left.Add(pieceToken);
            }
        }
        return commas == 1 && left.Count > 0 && right.Count > 0;
    }

    /// <summary>Reads one side of a cell pair: a number, `my &lt;var&gt;`, `other's &lt;var&gt;`,
    /// or a bare global name, with optional `+ - * /` arithmetic over them.</summary>
    public static bool TryReadCellSide(List<Token> tokens, out ValueNode value)
    {
        value = null;
        if (tokens == null || tokens.Count == 0)
            return false;
        var parts = new List<ValueNode>();
        var ops = new List<char>();
        int segmentStart = 0;
        for (int i = 0; i <= tokens.Count; i++)
        {
            bool atOperator = i < tokens.Count && IsCellOperator(tokens[i]);
            if (i != tokens.Count && !atOperator)
                continue;
            if (i == segmentStart)
                return false;
            ValueNode operand = ReadCellOperand(tokens.GetRange(segmentStart, i - segmentStart));
            if (operand == null)
                return false;
            parts.Add(operand);
            if (atOperator)
                ops.Add(tokens[i].Text[0]);
            segmentStart = i + 1;
        }
        value = ops.Count == 0 ? parts[0] : new ExpressionValue { Parts = parts, Ops = ops };
        return true;
    }

    private static ValueNode ReadCellOperand(List<Token> segment)
    {
        if (segment.Count == 1 && segment[0].Type == TokenType.Number)
            return new NumberValue { Line = segment[0].Line, Value = segment[0].Number };
        if (segment.Count == 2 && segment[0].Type == TokenType.Word && segment[1].Type == TokenType.Word)
        {
            if (segment[0].Text == "my")
                return new VariableValue { Line = segment[0].Line, Owner = "my", Name = segment[1].Text };
            if (segment[0].Text.EndsWith("'s", StringComparison.Ordinal) && segment[0].Text.Length > 2)
                return new VariableValue
                {
                    Line = segment[0].Line,
                    Owner = segment[0].Text.Substring(0, segment[0].Text.Length - 2),
                    Name = segment[1].Text,
                };
        }
        if (segment.Count == 1 && segment[0].Type == TokenType.Word && segment[0].Text != "my" &&
            segment[0].Text != "other")
            return new VariableValue { Line = segment[0].Line, Name = segment[0].Text };
        return null;
    }

    /// <summary>`cell &lt;x&gt;,&lt;z&gt;` inside a condition: reads the two sides up to the `is`
    /// that follows them. <paramref name="isIndex"/> is where that `is` sits.</summary>
    public static bool TryReadCellPairUntilIs(List<Token> words, int from, int toExclusive,
        out ValueNode xNode, out ValueNode zNode, out int isIndex)
    {
        xNode = null;
        zNode = null;
        isIndex = -1;
        if (words == null)
            return false;
        for (int i = from; i < toExclusive; i++)
        {
            if (words[i].Type == TokenType.Word && words[i].Text == "is")
            {
                isIndex = i;
                break;
            }
        }
        if (isIndex < 0)
            return false;
        if (!TrySplitCellOperands(words, from, isIndex, out List<Token> left, out List<Token> right) ||
            !TryReadCellSide(left, out xNode) || !TryReadCellSide(right, out zNode))
        {
            xNode = null;
            zNode = null;
            return false;
        }
        return true;
    }

    /// <summary>`cell &lt;x&gt;,&lt;z&gt;` at the end of an action line (`move X to cell …`):
    /// the two sides must take every token to the end of the line.</summary>
    public static bool TryReadCellPairToEnd(List<Token> words, int from,
        out ValueNode xNode, out ValueNode zNode)
    {
        xNode = null;
        zNode = null;
        if (words == null || from >= words.Count)
            return false;
        if (!TrySplitCellOperands(words, from, words.Count, out List<Token> left, out List<Token> right) ||
            !TryReadCellSide(left, out xNode) || !TryReadCellSide(right, out zNode))
        {
            xNode = null;
            zNode = null;
            return false;
        }
        return true;
    }

    /// <summary>The cell number a cell value evaluates to, rounded to a whole cell.</summary>
    public static long CellCoordinate(ValueNode node, EventContext context)
    {
        if (node == null || context == null)
            return 0;
        return (long)Math.Round(ValueEvaluator.Evaluate(node, context.Resolve).AsNumber());
    }

    /// <summary>Whether an actor answers to `&lt;thing&gt;` in a grid query: its name (numbered
    /// clones included) or its tag, the same rule `repeat for each` uses.</summary>
    public static bool MatchesThingOrTag(IEventWorld world, object actor, string thing)
    {
        if (world == null || actor == null || string.IsNullOrEmpty(thing))
            return false;
        if (NameMatchesThing(world.NameOf(actor), thing))
            return true;
        return world.HasTag(actor, thing);
    }

    /// <summary>How many live actors match `&lt;thing&gt;` right now (name or tag).</summary>
    public static int CountThingActors(IEventWorld world, string thing)
    {
        if (world == null || string.IsNullOrEmpty(thing))
            return 0;
        int count = 0;
        foreach (object actor in world.Actors())
            if (MatchesThingOrTag(world, actor, thing))
                count++;
        return count;
    }

    /// <summary>Whether any actor other than <paramref name="self"/> sits in the cell,
    /// optionally filtered by name or tag (`byThing` empty or `any` takes every actor). Plain
    /// data in and out, so the rule can be checked headlessly.</summary>
    public static bool CellOccupiedCore(IEnumerable<(long X, long Z, object Actor)> occupants,
        IEventWorld world, object self, long cellX, long cellZ, string byThing)
    {
        if (occupants == null)
            return false;
        bool any = string.IsNullOrEmpty(byThing) ||
                   string.Equals(byThing, "any", StringComparison.OrdinalIgnoreCase);
        foreach ((long X, long Z, object Actor) occupant in occupants)
        {
            if (occupant.Actor == null || ReferenceEquals(occupant.Actor, self))
                continue;
            if (occupant.X != cellX || occupant.Z != cellZ)
                continue;
            if (any || MatchesThingOrTag(world, occupant.Actor, byThing))
                return true;
        }
        return false;
    }

    /// <summary>Actors of one name or tag on one grid line: row `n` is every cell with
    /// Z == n, column `n` is every cell with X == n.</summary>
    public static int CountThingInLine(IEnumerable<(long X, long Z, object Actor)> occupants,
        IEventWorld world, string thing, long line, bool column)
    {
        if (occupants == null)
            return 0;
        int count = 0;
        foreach ((long X, long Z, object Actor) occupant in occupants)
        {
            if (!MatchesThingOrTag(world, occupant.Actor, thing))
                continue;
            if ((column ? occupant.X : occupant.Z) == line)
                count++;
        }
        return count;
    }

    /// <summary>Every live engine actor as a grid cell and its object, measured with the given
    /// cell size.</summary>
    private static List<(long X, long Z, object Actor)> GridOccupants(IEventWorld world, double size)
    {
        var result = new List<(long X, long Z, object Actor)>();
        if (world == null)
            return result;
        foreach (object actor in world.Actors())
        {
            GameObject go = actor as GameObject;
            if (go == null)
                continue;
            Vector3 pos = go.transform.position;
            result.Add((CellIndexOf(pos.x, size), CellIndexOf(pos.z, size), actor));
        }
        return result;
    }

    /// <summary>`cell &lt;x&gt;,&lt;z&gt; is occupied [by …]` at run time, with the cell size
    /// resolved from the acting actor.</summary>
    public bool CellOccupiedAt(long cellX, long cellZ, string byThing, object self, double size)
    {
        if (World == null)
            return false;
        return CellOccupiedCore(GridOccupants(World, size), World, self, cellX, cellZ, byThing);
    }

    /// <summary>Reads a `count of &lt;thing&gt; [in row &lt;n&gt; | in column &lt;n&gt;]` name:
    /// the whole count when no line is named, else the named actors whose cell is on that line
    /// (row n = cell Z n, column n = cell X n). The line index is read live from the stored
    /// expression, so `in row my R` follows a loop counter.</summary>
    public ValueBox CountOfValue(EventContext context, string name)
    {
        if (string.IsNullOrEmpty(name) ||
            !name.StartsWith(CountPrefix, StringComparison.OrdinalIgnoreCase))
            return ValueBox.OfNumber(0);
        string rest = name.Substring(CountPrefix.Length).Trim();
        int at = rest.IndexOf(" in row ", StringComparison.OrdinalIgnoreCase);
        bool column = false;
        if (at < 0)
        {
            at = rest.IndexOf(" in column ", StringComparison.OrdinalIgnoreCase);
            column = true;
        }
        string thing = at >= 0 ? rest.Substring(0, at).Trim() : rest;
        if (World == null || string.IsNullOrEmpty(thing))
            return ValueBox.OfNumber(0);
        if (at < 0)
            return ValueBox.OfNumber(CountThingActors(World, thing));
        string exprText = rest.Substring(at + (column ? " in column ".Length : " in row ".Length)).Trim();
        var tokens = new List<Token>();
        foreach (string word in exprText.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                tokens.Add(new Token { Type = TokenType.Number, Text = word, Number = number });
            else
                tokens.Add(new Token { Type = TokenType.Word, Text = word });
        }
        if (context == null || !TryReadCellSide(tokens, out ValueNode indexNode))
            return ValueBox.OfNumber(0);
        long line = CellCoordinate(indexNode, context);
        double size = ArcadeCellSize(context.Variables ?? Variables, context.Me);
        return ValueBox.OfNumber(CountThingInLine(GridOccupants(World, size), World, thing, line, column));
    }

    /// <summary>`move &lt;thing&gt; to cell &lt;x&gt;,&lt;z&gt;` (Task 65.1): puts the named actor
    /// on the centre of that cell, keeping its height. No wall check and no turn — a placement,
    /// the counterpart to `step`'s facing-relative hop.</summary>
    private void MoveActorToCell(EventContext context, ActionSpec spec)
    {
        GameObject go = ResolveActor(context, spec.Thing);
        if (go == null)
            return;
        double size = ArcadeCellSize(context.Variables, go);
        long cx = CellCoordinate(spec.CellX, context);
        long cz = CellCoordinate(spec.CellZ, context);
        Vector3 pos = go.transform.position;
        go.transform.position = new Vector3(
            (float)CellCenterOf(cx, size), pos.y, (float)CellCenterOf(cz, size));
        SheetInstance sheet = SheetForActor(go);
        if (sheet != null)
            ClearWander(sheet);
    }

    // ---- Task 65.3: piece rotation (Tetris) ----

    /// <summary>Wraps a yaw angle into [0, 360).</summary>
    public static double NormalizeYaw(double yaw)
    {
        double wrapped = yaw % 360.0;
        return wrapped < 0 ? wrapped + 360.0 : wrapped;
    }

    /// <summary>The exact yaw `turn by &lt;degrees&gt; on grid` lands on: the current yaw
    /// rounded to its nearest quarter turn plus the turn rounded to whole quarter turns
    /// (positive = right / clockwise from above). Always a multiple of 90 in [0, 360).</summary>
    public static double QuarterTurnYaw(double currentYaw, double degrees)
    {
        long current = (long)Math.Round(NormalizeYaw(currentYaw) / 90.0, MidpointRounding.AwayFromZero);
        long turn = (long)Math.Round(degrees / 90.0, MidpointRounding.AwayFromZero);
        long target = ((current + turn) % 4 + 4) % 4;
        return target * 90.0;
    }

    /// <summary>Settles one actor onto the centre of the cell it stands in, keeping its
    /// height — the body of `snap to grid`, shared with the piece turn.</summary>
    private static void SnapActorToCell(GameObject go, double size)
    {
        Vector3 pos = go.transform.position;
        go.transform.position = new Vector3(
            (float)ConstructionManager.SnapToGrid(pos.x, size), pos.y,
            (float)ConstructionManager.SnapToGrid(pos.z, size));
    }

    /// <summary>`turn by &lt;degrees&gt; on grid` (Task 65.3): turns this actor to an exact
    /// quarter-turn yaw (its parented children ride along) and snaps every child onto the
    /// centre of the cell it lands in, so a piece made of blocks stays cell-aligned.</summary>
    private void TurnOnGrid(EventContext context, ActionSpec spec)
    {
        GameObject go = context.Me;
        if (go == null)
            return;
        double size = ArcadeCellSize(context.Variables, go);
        double yaw = QuarterTurnYaw(go.transform.eulerAngles.y, spec.Number);
        go.transform.rotation = Quaternion.Euler(0f, (float)yaw, 0f);
        SnapActorToCell(go, size);
        var stack = new Stack<Transform>();
        for (int i = 0; i < go.transform.childCount; i++)
            stack.Push(go.transform.GetChild(i));
        while (stack.Count > 0)
        {
            Transform child = stack.Pop();
            SnapActorToCell(child.gameObject, size);
            for (int i = 0; i < child.childCount; i++)
                stack.Push(child.GetChild(i));
        }
    }

    /// <summary>Whether a footprint fits with its pivot at a cell: every footprint offset
    /// lands inside the board (when <paramref name="gridWidth"/> / <paramref name="gridDepth"/>
    /// are above 0 — 0 means that axis is unbounded) and on a cell no other actor occupies.
    /// <paramref name="occupied"/> holds only the other actors' cells. Plain data in and out,
    /// so the rule can be checked headlessly, like <see cref="CellOccupiedCore"/>.</summary>
    public static bool FitsCore(IEnumerable<(long X, long Z)> occupied,
        IReadOnlyList<(long DX, long DZ)> footprint, long cellX, long cellZ,
        int gridWidth, int gridDepth)
    {
        if (footprint == null || footprint.Count == 0)
            return false;
        var taken = new HashSet<(long X, long Z)>();
        if (occupied != null)
            foreach ((long X, long Z) cell in occupied)
                taken.Add(cell);
        var tested = new HashSet<(long X, long Z)>();
        foreach ((long DX, long DZ) offset in footprint)
        {
            long x = cellX + offset.DX;
            long z = cellZ + offset.DZ;
            if (!tested.Add((x, z)))
                continue;
            if (gridWidth > 0 && (x < 0 || x >= gridWidth))
                return false;
            if (gridDepth > 0 && (z < 0 || z >= gridDepth))
                return false;
            if (taken.Contains((x, z)))
                return false;
        }
        return true;
    }

    /// <summary>A board bound read from a global (`GridWidth` along X, `GridDepth` along Z):
    /// a positive value limits that axis, anything else leaves it unbounded (0).</summary>
    public static int GridBound(EventVariables variables, string name)
    {
        if (variables == null || !variables.HasGlobal(name))
            return 0;
        double value = variables.GetGlobal(name).AsNumber();
        if (value <= 0)
            return 0;
        return (int)Math.Round(value);
    }

    /// <summary>Whether this actor and its parented children fit with the actor's pivot put
    /// at the given cell: every actor in the piece must land in bounds and on a cell no
    /// other actor occupies (the piece's own actors never block it).</summary>
    public bool FitsAt(EventVariables variables, GameObject me, long cellX, long cellZ, double size)
    {
        if (me == null || World == null)
            return false;
        var group = new HashSet<GameObject> { me };
        var stack = new Stack<Transform>();
        for (int i = 0; i < me.transform.childCount; i++)
            stack.Push(me.transform.GetChild(i));
        while (stack.Count > 0)
        {
            Transform child = stack.Pop();
            group.Add(child.gameObject);
            for (int i = 0; i < child.childCount; i++)
                stack.Push(child.GetChild(i));
        }
        Vector3 mePos = me.transform.position;
        long homeX = CellIndexOf(mePos.x, size);
        long homeZ = CellIndexOf(mePos.z, size);
        var footprint = new List<(long DX, long DZ)>();
        foreach (GameObject part in group)
        {
            Vector3 pos = part.transform.position;
            footprint.Add((CellIndexOf(pos.x, size) - homeX, CellIndexOf(pos.z, size) - homeZ));
        }
        var occupied = new List<(long X, long Z)>();
        foreach (object actor in World.Actors())
        {
            GameObject go = actor as GameObject;
            if (go == null || group.Contains(go))
                continue;
            Vector3 pos = go.transform.position;
            occupied.Add((CellIndexOf(pos.x, size), CellIndexOf(pos.z, size)));
        }
        return FitsCore(occupied, footprint, cellX, cellZ,
            GridBound(variables, "GridWidth"), GridBound(variables, "GridDepth"));
    }

    // ---- Task 65.4: falling pieces (Tetris) ----

    /// <summary>The tag `lock to grid` puts on a settled piece and its blocks: registered in
    /// the project's Tags and Layers, so `cell &lt;x&gt;,&lt;z&gt; is occupied by Locked` and
    /// `count of Locked` find the settled board cells.</summary>
    public const string LockedTag = "Locked";

    /// <summary>`fall &lt;n&gt; cells [speed &lt;n&gt;]` (Task 65.4): without a speed, drop whole
    /// cells at once until the count is spent or the cell below refuses; with a speed above 0,
    /// store the descent on the sheet and let <see cref="TickFalling"/> step one cell at a time.
    /// A refused cell raises `when me lands` on this sheet's actor.</summary>
    private void ExecuteFall(EventContext context, ActionSpec spec)
    {
        GameObject go = context.Me;
        SheetInstance sheet = context.Sheet;
        if (go == null || sheet == null)
            return;
        int cells = spec.FallCells < 1 ? 1 : spec.FallCells;
        double speed = spec.FallSpeedNode != null
            ? ValueEvaluator.Evaluate(spec.FallSpeedNode, context.Resolve).AsNumber()
            : 0.0;
        if (speed > 0)
        {
            sheet.Falling = true;
            sheet.FallCellsLeft = cells;
            sheet.FallSpeed = speed;
            sheet.FallAccum = 0.0;
            return;
        }
        sheet.Falling = false;
        sheet.FallCellsLeft = 0;
        sheet.FallAccum = 0.0;
        double size = ArcadeCellSize(context.Variables, go);
        for (int step = 0; step < cells; step++)
        {
            if (!TryFallOneCell(context.Variables, go, size))
            {
                LandPiece(go);
                return;
            }
        }
    }

    /// <summary>Moves the piece down one cell (row index Z minus 1) when every footprint cell
    /// fits at the shifted row; keeps the actor's height and its x. False when a block or the
    /// board floor refuses the cell below.</summary>
    private bool TryFallOneCell(EventVariables vars, GameObject go, double size)
    {
        Vector3 pos = go.transform.position;
        long cx = CellIndexOf(pos.x, size);
        long cz = CellIndexOf(pos.z, size);
        if (!FitsAt(vars, go, cx, cz - 1, size))
            return false;
        go.transform.position = new Vector3(
            (float)CellCenterOf(cx, size), pos.y, (float)CellCenterOf(cz - 1, size));
        return true;
    }

    /// <summary>Stops any paced fall on this actor and raises `when me lands` (the same
    /// `Lands` push the building landing uses, naming the actor in `Other`).</summary>
    private void LandPiece(GameObject go)
    {
        SheetInstance sheet = SheetForActor(go);
        if (sheet != null)
        {
            sheet.Falling = false;
            sheet.FallCellsLeft = 0;
            sheet.FallAccum = 0.0;
        }
        RaisePush(go, new PushSignal
        {
            Kind = TriggerKind.Lands,
            Name = World != null ? World.NameOf(go) : go.name,
            Other = go,
        });
    }

    /// <summary>Paced falling (Task 65.4): each tick adds `delta * speed` cells to the sheet's
    /// carry; every whole cell is one `fall` step, stopping on the count or on the first
    /// refusal (which raises `when me lands`).</summary>
    private void TickFalling(double delta)
    {
        if (delta <= 0 || Sheets.Count == 0)
            return;
        for (int s = 0; s < Sheets.Count; s++)
        {
            SheetInstance sheet = Sheets[s];
            if (!Alive(sheet) || sheet.Actor == null || !sheet.Falling)
                continue;
            EventVariables vars = sheet.Variables ?? Variables;
            double size = ArcadeCellSize(vars, sheet.Actor);
            sheet.FallAccum += delta * sheet.FallSpeed;
            while (sheet.Falling && sheet.FallAccum >= 1.0)
            {
                sheet.FallAccum -= 1.0;
                if (sheet.FallCellsLeft <= 0)
                {
                    sheet.Falling = false;
                    sheet.FallAccum = 0.0;
                    break;
                }
                if (!TryFallOneCell(vars, sheet.Actor, size))
                {
                    LandPiece(sheet.Actor);
                    break;
                }
                sheet.FallCellsLeft--;
                if (sheet.FallCellsLeft <= 0)
                {
                    sheet.Falling = false;
                    sheet.FallAccum = 0.0;
                    break;
                }
            }
        }
    }

    /// <summary>`lock to grid` (Task 65.4): freezes the acting piece — clears its fall state,
    /// settles the actor and every parented child onto their cell centres, and tags them all
    /// `Locked` so occupancy queries and `count of Locked` see them as settled board cells.</summary>
    private void ExecuteLockToGrid(EventContext context)
    {
        GameObject go = context.Me;
        if (go == null)
            return;
        SheetInstance sheet = context.Sheet;
        if (sheet != null)
        {
            sheet.Falling = false;
            sheet.FallCellsLeft = 0;
            sheet.FallSpeed = 0.0;
            sheet.FallAccum = 0.0;
        }
        double size = ArcadeCellSize(context.Variables, go);
        SnapActorToCell(go, size);
        SetLockedTag(go);
        var stack = new Stack<Transform>();
        for (int i = 0; i < go.transform.childCount; i++)
            stack.Push(go.transform.GetChild(i));
        while (stack.Count > 0)
        {
            Transform child = stack.Pop();
            SnapActorToCell(child.gameObject, size);
            SetLockedTag(child.gameObject);
            for (int i = 0; i < child.childCount; i++)
                stack.Push(child.GetChild(i));
        }
    }

    private void SetLockedTag(GameObject go)
    {
        try
        {
            go.tag = LockedTag;
        }
        catch (ArgumentException)
        {
            if (warnedActions.Add("locked-tag"))
                Debug.LogWarning("EventRuntime: `lock to grid` needs the \"" + LockedTag +
                                 "\" tag in Project Settings > Tags and Layers; the piece is snapped but not tagged");
        }
    }
}
