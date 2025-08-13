// RogueWave - Single-file C# Top-down Roguelike (WinForms)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new GameForm());
    }
}

public class GameForm : Form
{
    const int TILE_SIZE = 24;
    const int MAP_W = 40;
    const int MAP_H = 28;
    const int VIEW_RADIUS = 6;

    TileType[,] map = new TileType[MAP_W, MAP_H];
    bool[,] visible = new bool[MAP_W, MAP_H];
    bool[,] explored = new bool[MAP_W, MAP_H];

    Player player;
    List<Enemy> enemies = new List<Enemy>();
    List<Item> items = new List<Item>();

    Random rng = new Random();
    Timer timer = new Timer();
    bool paused = false;
    Font hudFont = new Font("Consolas", 10);

    public GameForm()
    {
        this.DoubleBuffered = true;
        this.ClientSize = new Size(MAP_W * TILE_SIZE + 200, MAP_H * TILE_SIZE);
        this.Text = "RogueWave";
        this.FormBorderStyle = FormBorderStyle.FixedSingle;
        this.MaximizeBox = false;

        StartNewGame();

        timer.Interval = 1000 / 30; // 30 FPS
        timer.Tick += (s, e) => { if (!paused) { UpdateGame(); } Invalidate(); };
        timer.Start();

        this.KeyDown += GameForm_KeyDown;
        this.Paint += GameForm_Paint;
    }

    void StartNewGame()
    {
        for (int x = 0; x < MAP_W; x++)
            for (int y = 0; y < MAP_H; y++)
                map[x, y] = TileType.Wall;

        GenerateDungeon();

        var pos = FindRandomFloor();
        player = new Player(pos.X, pos.Y);

        enemies.Clear();
        items.Clear();

        int enemyCount = 12;
        for (int i = 0; i < enemyCount; i++)
        {
            var epos = FindRandomFloor();
            enemies.Add(new Enemy(epos.X, epos.Y, rng.Next(1, 4)));
        }

        for (int i = 0; i < 8; i++)
        {
            var ipos = FindRandomFloor();
            items.Add(new Item(ipos.X, ipos.Y, i % 2 == 0 ? ItemType.Health : ItemType.Damage));
        }

        visible = new bool[MAP_W, MAP_H];
        explored = new bool[MAP_W, MAP_H];
        UpdateVisibility();
    }

    void GenerateDungeon()
    {
        List<Rectangle> rooms = new List<Rectangle>();
        int attempts = 60;
        for (int i = 0; i < attempts; i++)
        {
            int w = rng.Next(4, 10);
            int h = rng.Next(4, 8);
            int x = rng.Next(1, MAP_W - w - 1);
            int y = rng.Next(1, MAP_H - h - 1);
            var r = new Rectangle(x, y, w, h);
            bool ok = true;
            foreach (var rr in rooms) if (rr.IntersectsWith(r)) { ok = false; break; }
            if (!ok) continue;
            rooms.Add(r);
            for (int rx = r.Left; rx < r.Right; rx++)
                for (int ry = r.Top; ry < r.Bottom; ry++)
                    map[rx, ry] = TileType.Floor;
        }

        for (int i = 1; i < rooms.Count; i++)
        {
            var a = CenterOf(rooms[i - 1]);
            var b = CenterOf(rooms[i]);
            if (rng.Next(0, 2) == 0)
            {
                CarveHorizontal(a.X, b.X, a.Y);
                CarveVertical(a.Y, b.Y, b.X);
            }
            else
            {
                CarveVertical(a.Y, b.Y, a.X);
                CarveHorizontal(a.X, b.X, b.Y);
            }
        }

        for (int x = 1; x < MAP_W - 1; x++)
            for (int y = 1; y < MAP_H - 1; y++)
                if (map[x, y] == TileType.Floor && rng.NextDouble() < 0.02) map[x, y] = TileType.Wall;
    }

    Point CenterOf(Rectangle r) => new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
    void CarveHorizontal(int x1, int x2, int y)
    {
        if (x2 < x1) (x1, x2) = (x2, x1);
        for (int x = x1; x <= x2; x++) map[x, y] = TileType.Floor;
    }
    void CarveVertical(int y1, int y2, int x)
    {
        if (y2 < y1) (y1, y2) = (y2, y1);
        for (int y = y1; y <= y2; y++) map[x, y] = TileType.Floor;
    }

    Point FindRandomFloor()
    {
        while (true)
        {
            int x = rng.Next(1, MAP_W - 1);
            int y = rng.Next(1, MAP_H - 1);
            if (map[x, y] == TileType.Floor) return new Point(x, y);
        }
    }

    void GameForm_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { paused = !paused; Invalidate(); return; }
        if (e.KeyCode == Keys.F5) { StartNewGame(); return; }
        if (paused) return;

        int dx = 0, dy = 0;
        switch (e.KeyCode)
        {
            case Keys.Left: case Keys.A: dx = -1; break;
            case Keys.Right: case Keys.D: dx = 1; break;
            case Keys.Up: case Keys.W: dy = -1; break;
            case Keys.Down: case Keys.S: dy = 1; break;
            case Keys.Space: AttemptAttack(); return;
            case Keys.G: AttemptPickup(); return;
        }
        if (dx != 0 || dy != 0)
        {
            int nx = player.X + dx, ny = player.Y + dy;
            if (InBounds(nx, ny) && map[nx, ny] == TileType.Floor && !enemies.Any(en => en.X == nx && en.Y == ny))
            {
                player.X = nx; player.Y = ny;
                UpdateVisibility();
                foreach (var en in enemies.ToList()) en.TurnTaken = false;
                foreach (var en in enemies) EnemyAct(en);
            }
        }
    }

    void AttemptAttack()
    {
        var target = enemies.FirstOrDefault(en => Math.Abs(en.X - player.X) + Math.Abs(en.Y - player.Y) == 1);
        if (target != null)
        {
            int dmg = Math.Max(1, player.Damage + rng.Next(-1, 2));
            target.HP -= dmg;
            if (target.HP <= 0) { enemies.Remove(target); player.GainXP(10); }

            if (target != null && target.HP > 0)
            {
                player.HP -= target.Damage;
                if (player.HP <= 0) { OnPlayerDeath(); }
            }
        }
    }

    void AttemptPickup()
    {
        var it = items.FirstOrDefault(i => i.X == player.X && i.Y == player.Y);
        if (it != null)
        {
            if (it.Type == ItemType.Health) player.HP = Math.Min(player.MaxHP, player.HP + 8);
            else if (it.Type == ItemType.Damage) player.Damage += 1;
            items.Remove(it);
        }
    }

    void OnPlayerDeath()
    {
        paused = true;
        var res = MessageBox.Show($"You died! Score: {player.Level} - Restart?", "Dead", MessageBoxButtons.YesNo);
        if (res == DialogResult.Yes) { StartNewGame(); paused = false; }
        else this.Close();
    }

    void UpdateGame()
    {
        foreach (var en in enemies.ToList())
        {
            if (!en.TurnTaken) EnemyAct(en);
        }
    }

    void EnemyAct(Enemy en)
    {
        en.TurnTaken = true;
        if (Math.Abs(en.X - player.X) + Math.Abs(en.Y - player.Y) == 1)
        {
            player.HP -= en.Damage;
            if (player.HP <= 0) { OnPlayerDeath(); }
            return;
        }

        int dist = Math.Abs(en.X - player.X) + Math.Abs(en.Y - player.Y);
        if (dist <= 10)
        {
            var next = GetNextTowards(en.X, en.Y, player.X, player.Y);
            if (next.HasValue && !enemies.Any(o => o != en && o.X == next.Value.X && o.Y == next.Value.Y) && map[next.Value.X, next.Value.Y] == TileType.Floor)
            {
                en.X = next.Value.X; en.Y = next.Value.Y;
            }
        }
    }

    Point? GetNextTowards(int sx, int sy, int tx, int ty)
    {
        Queue<Point> q = new Queue<Point>();
        bool[,] seen = new bool[MAP_W, MAP_H];
        Point[,] parent = new Point[MAP_W, MAP_H];
        q.Enqueue(new Point(sx, sy));
        seen[sx, sy] = true;
        Point[] dirs = new[] { new Point(1,0), new Point(-1,0), new Point(0,1), new Point(0,-1) };
        while (q.Count > 0)
        {
            var p = q.Dequeue();
            if (p.X == tx && p.Y == ty) break;
            foreach (var d in dirs)
            {
                int nx = p.X + d.X, ny = p.Y + d.Y;
                if (!InBounds(nx, ny)) continue;
                if (seen[nx, ny]) continue;
                if (map[nx, ny] != TileType.Floor) continue;
                seen[nx, ny] = true;
                parent[nx, ny] = p;
                q.Enqueue(new Point(nx, ny));
            }
        }
        if (!seen[tx, ty]) return null;
        Point cur = new Point(tx, ty);
        while (!(parent[cur.X, cur.Y].X == sx && parent[cur.X, cur.Y].Y == sy) && !(cur.X==sx && cur.Y==sy))
        {
            cur = parent[cur.X, cur.Y];
        }
        if (cur.X==sx && cur.Y==sy)
        {
            foreach (var d in new[] { new Point(1,0), new Point(-1,0), new Point(0,1), new Point(0,-1) })
            {
                int nx = sx + d.X, ny = sy + d.Y;
                if (InBounds(nx, ny) && map[nx, ny] == TileType.Floor) return new Point(nx, ny);
            }
            return null;
        }
        return cur;
    }

    bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < MAP_W && y < MAP_H;

    void UpdateVisibility()
    {
        Array.Clear(visible, 0, visible.Length);
        for (int x = 0; x < MAP_W; x++)
            for (int y = 0; y < MAP_H; y++)
            {
                int dx = x - player.X, dy = y - player.Y;
                if (dx * dx + dy * dy <= VIEW_RADIUS * VIEW_RADIUS)
                {
                    visible[x, y] = true;
                    explored[x, y] = true;
                }
            }
    }

    void GameForm_Paint(object sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        for (int x = 0; x < MAP_W; x++)
            for (int y = 0; y < MAP_H; y++)
            {
                Rectangle r = new Rectangle(x * TILE_SIZE, y * TILE_SIZE, TILE_SIZE, TILE_SIZE);
                if (!explored[x, y]) { g.FillRectangle(Brushes.Black, r); continue; }
                if (!visible[x, y]) { g.FillRectangle(map[x, y] == TileType.Wall ? Brushes.DarkSlateGray : Brushes.DimGray, r); continue; }
                g.FillRectangle(map[x, y] == TileType.Wall ? Brushes.Gray : Brushes.LightGray, r);
                g.DrawRectangle(Pens.DarkGray, r);
            }

        foreach (var it in items) if (visible[it.X, it.Y]) { var r = new Rectangle(it.X*TILE_SIZE+4, it.Y*TILE_SIZE+4, TILE_SIZE-8, TILE_SIZE-8); if (it.Type == ItemType.Health) g.FillEllipse(Brushes.Red, r); else g.FillRectangle(Brushes.Gold, r); }
        foreach (var en in enemies) if (visible[en.X, en.Y]) { var r = new Rectangle(en.X*TILE_SIZE+2, en.Y*TILE_SIZE+2, TILE_SIZE-4, TILE_SIZE-4); Brush b = en.Type==1?Brushes.Green:(en.Type==2?Brushes.Orange:Brushes.Purple); g.FillEllipse(b, r); g.DrawString(en.HP.ToString(), hudFont, Brushes.Black, en.X*TILE_SIZE+4, en.Y*TILE_SIZE+4); }
        var pr = new Rectangle(player.X*TILE_SIZE+2, player.Y*TILE_SIZE+2, TILE_SIZE-4, TILE_SIZE-4); g.FillEllipse(Brushes.CornflowerBlue, pr); g.DrawEllipse(Pens.Black, pr);

        int hx = MAP_W*TILE_SIZE+8; int hy = 8; g.FillRectangle(Brushes.Black, hx-4, 0, this.ClientSize.Width-hx+4, this.ClientSize.Height); g.DrawString("RogueWave", new Font("Consolas", 18, FontStyle.Bold), Brushes.White, hx, hy); hy+=34; g.DrawString($"HP: {player.HP}/{player.MaxHP}", hudFont, Brushes.White, hx, hy); hy+=18; g.DrawString($"Level: {player.Level}", hudFont, Brushes.White, hx, hy); hy+=18; g.DrawString($"XP: {player.XP}/{player.XPToNext}", hudFont, Brushes.White, hx, hy); hy+=18; g.DrawString($"Damage: {player.Damage}", hudFont, Brushes.White, hx, hy); hy+=24; g.DrawString("Controls:", hudFont, Brushes.White, hx, hy); hy+=16; g.DrawString("Arrow keys / WASD - Move", hudFont, Brushes.White, hx, hy); hy+=16; g.DrawString("Space - Attack | G - Pickup", hudFont, Brushes.White, hx, hy); hy+=16; g.DrawString("Esc - Pause | F5 - Restart", hudFont, Brushes.White, hx, hy); hy+=24;

        if (paused) { var sf = new Font("Consolas", 28); var s = "PAUSED"; var size = g.MeasureString(s, sf); g.FillRectangle(new SolidBrush(Color.FromArgb(160, Color.Black)), 0, 0, MAP_W*TILE_SIZE, MAP_H*TILE_SIZE); g.DrawString(s, sf, Brushes.White, (MAP_W*TILE_SIZE-size.Width)/2, (MAP_H*TILE_SIZE-size.Height)/2); }
    }
}

public enum TileType { Wall, Floor }

public class Player
{
    public int X, Y;
    public int HP, MaxHP;
    public int XP;
    public int Level;
    public int XPToNext => 10 + Level * 10;
    public int Damage = 3;
    public Player(int x, int y) { X = x; Y = y; Level = 1; XP = 0; MaxHP = 30; HP = MaxHP; }
    public void GainXP(int v) { XP += v; while (XP >= XPToNext) { XP -= XPToNext; Level++; MaxHP += 5; HP = MaxHP; Damage += 1; } }
}

public class Enemy
{
    public int X, Y;
    public int HP;
    public int Damage;
    public int Type;
    public bool TurnTaken = false;
    public Enemy(int x, int y, int type) { X = x; Y = y; Type = type; if (type == 1) { HP = 6; Damage = 2; } else if (type == 2) { HP = 10; Damage = 3; } else { HP = 16; Damage = 4; } }
}

public enum ItemType { Health, Damage }
public class Item { public int X, Y; public ItemType Type; public Item(int x,int y,ItemType t){X=x;Y=y;Type=t;} }
