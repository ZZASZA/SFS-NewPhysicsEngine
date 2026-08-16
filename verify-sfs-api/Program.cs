using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace VerifySfsApi
{
    /// <summary>
    /// 反射验证工具：在【原版】Assembly-CSharp.dll 上验证 SFSRealPhysics Mod 的
    /// 全部补丁目标与依赖成员存在且签名匹配（MetadataLoadContext，不执行任何代码）。
    /// 用法：VerifySfsApi &lt;original_dlls目录&gt;
    /// </summary>
    public static class Program
    {
        private static int _failures;

        public static int Main(string[] args)
        {
            string dllDir = args.Length > 0 ? args[0] : @"E:\AI\PCSFS_Reverse\original_dlls";
            var paths = new List<string>();
            var exclude = new HashSet<string> { "mscorlib.dll", "System.Private.CoreLib.dll", "netstandard.dll" };
            foreach (string f in Directory.GetFiles(dllDir, "*.dll"))
                if (!exclude.Contains(Path.GetFileName(f))) paths.Add(f);
            // 核心程序集（System.Private.CoreLib 等）解析路径
            string runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            foreach (string f in Directory.GetFiles(runtimeDir, "*.dll"))
                if (!paths.Contains(f)) paths.Add(f);

            var resolver = new PathAssemblyResolver(paths);
            using var mlc = new MetadataLoadContext(resolver);
            // 直接加载主程序集
            Assembly ac = mlc.LoadFromAssemblyPath(Path.Combine(dllDir, "Assembly-CSharp.dll"));
            Assembly asm = ac;

            Console.WriteLine("== 验证 SFSRealPhysics 补丁目标（原版 Assembly-CSharp）==");
            Console.WriteLine($"  程序集: {ac.GetName().Name} v{ac.GetName().Version}");

            // ---- 1. 加热补丁目标 ----
            Type aeroFormula = ac.GetType("AeroFormula");
            Check(aeroFormula != null, "类型 AeroFormula 存在");
            MethodInfo getTemp = aeroFormula?.GetMethod("GetTemperature",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Check(getTemp != null, "AeroFormula.GetTemperature (private) 存在");
            if (getTemp != null)
            {
                ParameterInfo[] ps = getTemp.GetParameters();
                Check(ps.Length == 4, "GetTemperature 参数个数 = 4");
                Check(ps[0].ParameterType.Name == "Double" && ps[1].ParameterType.Name == "Double"
                    && ps[2].ParameterType.Name == "Double" && ps[3].ParameterType.Name == "Single",
                    "GetTemperature(double,double,double,float) 签名");
                Check(getTemp.ReturnType.Name == "Single", "GetTemperature 返回 float");
            }

            // ---- 2. 升力/失速补丁目标 ----
            Type aeroModule = ac.GetType("SFS.World.Drag.AeroModule");
            Check(aeroModule != null, "类型 AeroModule 存在");
            MethodInfo applyForce = aeroModule?.GetMethod("ApplyForce",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Check(applyForce != null, "AeroModule.ApplyForce (private) 存在");
            if (applyForce != null)
            {
                ParameterInfo[] ps = applyForce.GetParameters();
                Check(ps.Length == 4, "ApplyForce 参数个数 = 4");
                Check(ps[3].ParameterType.IsByRef && ps[3].Name == "g_ForSound", "ApplyForce 第4参 out float");
                Console.WriteLine($"    ApplyForce 参数: {string.Join(", ", ps.Select(p => p.ParameterType.Name))}");
            }
            MethodInfo calcDrag = aeroModule?.GetMethod("CalculateDragForce",
                BindingFlags.Static | BindingFlags.NonPublic);
            Check(calcDrag != null, "AeroModule.CalculateDragForce (private static) 存在");

            Type aeroRocket = ac.GetType("SFS.World.Drag.Aero_Rocket");
            Check(aeroRocket != null, "类型 Aero_Rocket 存在");
            FieldInfo rocketField = aeroRocket?.GetField("rocket");
            Check(rocketField != null, "Aero_Rocket.rocket 字段存在");
            if (rocketField != null) Console.WriteLine($"    rocket 类型: {rocketField.FieldType.FullName}");
            MethodInfo paraDrag = aeroRocket?.GetMethod("ApplyParachuteDrag",
                BindingFlags.Instance | BindingFlags.Public);
            Check(paraDrag != null, "Aero_Rocket.ApplyParachuteDrag (public) 存在");

            // ---- 3. 依赖成员 ----
            Type rocket = ac.GetType("SFS.World.Rocket");
            Check(rocket != null, "类型 Rocket 存在");
            FieldInfo rb2d = rocket?.GetField("rb2d");
            Check(rb2d != null && rb2d.FieldType.Name == "Rigidbody2D", "Rocket.rb2d (Rigidbody2D) 存在");

            Type location = ac.GetType("SFS.World.Location");
            Check(location != null, "类型 Location 存在");
            if (location != null)
            {
                FieldInfo vel = location.GetField("velocity");
                Check(vel != null && vel.FieldType.Name == "Double2", "Location.velocity (Double2)");
                FieldInfo planet = location.GetField("planet");
                Check(planet != null && planet.FieldType.Name == "Planet", "Location.planet (Planet)");
                PropertyInfo height = location.GetProperty("Height");
                Check(height != null && height.PropertyType.Name == "Double", "Location.Height (double)");
            }

            Type double2 = ac.GetType("Double2");
            Check(double2 != null, "类型 Double2 存在");
            if (double2 != null)
            {
                Check(double2.GetProperty("ToVector2") != null, "Double2.ToVector2 (属性) 存在");
                Check(double2.GetProperty("sqrMagnitude") != null, "Double2.sqrMagnitude 存在");
            }

            Type planetType = ac.GetType("SFS.WorldBase.Planet");
            if (planetType == null) planetType = ac.GetType("SFS.World.Planet");
            Check(planetType != null, "类型 Planet 存在");
            if (planetType != null)
            {
                MethodInfo density = planetType.GetMethod("GetAtmosphericDensity");
                Check(density != null, "Planet.GetAtmosphericDensity 存在");
                MethodInfo gravity = planetType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == "GetGravity" && m.GetParameters().Length == 1);
                Check(gravity != null, "Planet.GetGravity(Double2) 存在（多体补丁目标）");
                MethodInfo solarPos = planetType.GetMethod("GetSolarSystemPosition", Type.EmptyTypes);
                Check(solarPos != null, "Planet.GetSolarSystemPosition() 存在");
                FieldInfo mass = planetType.GetField("mass");
                Check(mass != null && mass.FieldType.Name == "Double", "Planet.mass (Double, μ) 存在");
                FieldInfo dataF = planetType.GetField("data");
                Check(dataF != null && dataF.FieldType.Name == "PlanetData", "Planet.data (PlanetData) 存在");
            }

            // ---- per-planet heating patch dependencies ----
            Type pdType = ac.GetType("SFS.WorldBase.PlanetData");
            if (pdType != null)
            {
                Check(pdType.GetField("hasAtmospherePhysics") != null, "PlanetData.hasAtmospherePhysics 存在");
                FieldInfo atmoPhys = pdType.GetField("atmospherePhysics");
                Check(atmoPhys != null, "PlanetData.atmospherePhysics 存在");
                if (atmoPhys != null)
                {
                    Type ap = atmoPhys.FieldType;
                    Check(ap.GetField("density") != null, "Atmosphere_Physics.density 存在");
                }
            }
            MethodInfo gtaw = aeroModule?.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == "GetTemperatureAndShockwave");
            Check(gtaw != null, "AeroModule.GetTemperatureAndShockwave (static) 存在");

            // ---- 4. 多体补丁依赖 ----
            Type baseType = ac.GetType("SFS.Base");
            Check(baseType != null, "类型 Base 存在");
            if (baseType != null)
            {
                FieldInfo pl = baseType.GetField("planetLoader");
                Check(pl != null && pl.FieldType.Name == "PlanetLoader", "Base.planetLoader (PlanetLoader) 存在");
            }
            Type loaderType = ac.GetType("SFS.WorldBase.PlanetLoader");
            Check(loaderType != null, "类型 PlanetLoader 存在");
            if (loaderType != null)
            {
                FieldInfo planets = loaderType.GetField("planets");
                Check(planets != null, "PlanetLoader.planets (Dictionary) 存在");
            }

            // ---- 5. N 体轨道模式补丁目标 ----
            Type trajType = ac.GetType("SFS.World.Trajectory");
            Check(trajType != null, "类型 Trajectory 存在");
            if (trajType != null)
            {
                MethodInfo gl = trajType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == "GetLocation" && m.GetParameters().Length == 1);
                Check(gl != null, "Trajectory.GetLocation(double) 存在");
                MethodInfo cpt = trajType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == "CheckPathTransition" && m.GetParameters().Length == 1);
                Check(cpt != null, "Trajectory.CheckPathTransition(double) 存在");
                FieldInfo pathsF = trajType.GetField("paths");
                Check(pathsF != null, "Trajectory.paths 存在");
            }
            Type trajDrawer = ac.GetType("SFS.World.Maps.TrajectoryDrawer");
            Check(trajDrawer != null, "类型 TrajectoryDrawer 存在");
            if (trajDrawer != null)
            {
                MethodInfo ds = trajDrawer.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(m => m.Name == "DrawSolid");
                Check(ds != null, "TrajectoryDrawer.DrawSolid 存在");
            }
            Type mapDrawer = ac.GetType("SFS.World.Maps.MapDrawer");
            Check(mapDrawer != null, "类型 MapDrawer 存在");
            if (mapDrawer != null)
            {
                MethodInfo gp = mapDrawer.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(m => m.Name == "GetPosition" && m.GetParameters().Length == 2);
                Check(gp != null, "MapDrawer.GetPosition(Planet,Double2) 存在");
            }
            Type mapType = ac.GetType("SFS.World.Maps.Map");
            Check(mapType != null, "类型 Map 存在");
            if (mapType != null)
            {
                FieldInfo sl = mapType.GetField("solidLine");
                Check(sl != null, "Map.solidLine (LineDrawer) 存在");
            }
            Type wt = ac.GetType("SFS.World.WorldTime");
            Check(wt != null, "类型 WorldTime 存在");
            if (wt != null)
            {
                FieldInfo main = wt.GetField("main");
                Check(main != null, "WorldTime.main 存在");
            }
            if (planetType != null)
            {
                FieldInfo orbitF = planetType.GetField("orbit");
                Check(orbitF != null && orbitF.FieldType.Name == "Orbit", "Planet.orbit (Orbit) 存在");
            }
            Type pd = ac.GetType("SFS.WorldBase.PlanetData");
            Check(pd != null, "类型 PlanetData 存在");
            if (pd != null)
            {
                FieldInfo hasOrbit = pd.GetField("hasOrbit");
                Check(hasOrbit != null, "PlanetData.hasOrbit 存在");
            }

            // ---- 结果 ----
            Console.WriteLine();
            Console.WriteLine(_failures == 0
                ? "== 验证通过: 全部补丁目标与依赖签名匹配 =="
                : $"== 验证失败: {_failures} 项不匹配 ==");
            return _failures == 0 ? 0 : 1;
        }

        private static void Check(bool condition, string desc)
        {
            Console.WriteLine($"  {(condition ? "PASS" : "FAIL")}  {desc}");
            if (!condition) _failures++;
        }
    }
}
