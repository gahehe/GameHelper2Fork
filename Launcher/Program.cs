// <copyright file="Program.cs" company="None">
// Copyright (c) None. All rights reserved.
// </copyright>

namespace Launcher
{
    using System;
    using System.Diagnostics;

    public static class Program
    {
        private static void Main(string[] args)
        {
            if (UpdateInstaller.IsRequested(args))
            {
                UpdateInstaller.Run(args);
                return;
            }

            if (ReleaseManifest.IsCreateRequested(args))
            {
                ReleaseManifest.Create(args[1]);
                return;
            }

            if (!GameHelperFinder.TryFindGameHelperExe(out var gameHelperDir, out var gameHelperLoc))
            {
                Console.WriteLine($"GameHelper.exe was not found in {gameHelperDir}");
                Console.ReadKey();
                return;
            }
            
            try
            {
                Console.WriteLine("\n\nPreparing GameHelper...");
                var newName = MiscHelper.GenerateRandomString();
                TemporaryFileManager.Purge();
                //TODO: if functionality extends, should probably utilize an argument parser, but good for now
            
                var gameHelperPath = GameHelperTransformer.TransformGameHelperExecutable(gameHelperDir, gameHelperLoc, newName);
                Console.WriteLine($"Starting GameHelper at '{gameHelperPath}'...");
                Process.Start(gameHelperPath);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to launch GameHelper due to: {ex}");
                Console.ReadKey();
            }
        }
    }
}
