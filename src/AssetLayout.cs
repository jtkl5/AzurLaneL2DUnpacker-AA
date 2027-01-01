using System;
using System.IO;

namespace AzurLaneL2D
{
    /// <summary>Find the selected resource or the first complete root inside a ZIP/APK.</summary>
    public sealed class AssetLayout
    {
        public string Input { get; private set; }
        public string Root { get; private set; }
        public string PaintingDir { get; private set; }
        public string SpineDir { get; private set; }
        public string Live2DDir { get; private set; }
        public string AdditionalLive2DDir { get; private set; }
        public string SelectedCategory { get; private set; }
        public bool IsFile { get { return FilePath != null; } }
        public string FilePath { get; private set; }
        public bool HasAnyCategory
        {
            get { return PaintingDir != null || SpineDir != null || Live2DDir != null; }
        }

        public static AssetLayout Discover(string input)
        {
            AssetLayout layout = new AssetLayout { Input = input };
            if (string.IsNullOrWhiteSpace(input)) return layout;

            string full = Path.GetFullPath(input);
            if (File.Exists(full)) layout.FilePath = full;
            string directory = layout.IsFile ? Path.GetDirectoryName(full) : full;
            if (!Directory.Exists(directory)) return layout;
            layout.Root = directory;

            // Prefer an explicitly selected category over any sibling folders.
            DirectoryInfo dir = new DirectoryInfo(directory);
            for (DirectoryInfo current = dir; current != null && current.Parent != null; current = current.Parent)
            {
                string category = current.Name.ToLowerInvariant();
                if (category == "assetbundles") break;
                if (category == "painting" || category == "paintingface" || category == "paintings")
                {
                    layout.Root = current.Parent.FullName;
                    layout.SelectedCategory = "painting";
                    layout.PaintingDir = Path.Combine(layout.Root, "painting");
                    return layout;
                }
                if (category == "spinepainting" || category == "live2d" || category == "l2d")
                {
                    // A loose L2D collection may itself contain an AssetBundles folder.
                    if (category == "l2d" && !layout.IsFile && HasResourceChildren(dir.FullName)) break;
                    layout.Root = current.Parent.FullName;
                    if (category == "spinepainting")
                    {
                        layout.SelectedCategory = "spinepainting";
                        layout.SpineDir = directory;
                    }
                    else
                    {
                        layout.SelectedCategory = "live2d";
                        layout.Live2DDir = directory;
                    }
                    return layout;
                }
            }
            if (!layout.IsFile)
            {
                layout.Root = FindRoot(directory, 6) ?? directory;
                layout.PaintingDir = Child(layout.Root, "painting");
                layout.SpineDir = Child(layout.Root, "spinepainting");
                layout.Live2DDir = Child(layout.Root, "live2d");
                string shortDir = Child(layout.Root, "l2d");
                if (layout.Live2DDir == null) layout.Live2DDir = shortDir;
                else layout.AdditionalLive2DDir = shortDir;
            }
            return layout;
        }

        private static string Child(string root, string name)
        {
            string path = Path.Combine(root, name);
            return Directory.Exists(path) ? path : null;
        }

        private static bool HasResourceChildren(string dir)
        {
            return Child(dir, "painting") != null || Child(dir, "spinepainting") != null ||
                   Child(dir, "live2d") != null || Child(dir, "l2d") != null;
        }

        private static string FindRoot(string dir, int remaining)
        {
            if (HasResourceChildren(dir)) return dir;
            if (remaining <= 0) return null;
            string[] children;
            try { children = Directory.GetDirectories(dir); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            foreach (string child in children)
            {
                try
                {
                    if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) continue;
                }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                string root = FindRoot(child, remaining - 1);
                if (root != null) return root;
            }
            return null;
        }
    }
}
