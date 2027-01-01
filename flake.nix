{
  description = "BetterCustomAlbums - Muse Dash mod: reliable hot reload and in-game mdmc.moe downloads";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-unstable";

  outputs = { nixpkgs, ... }:
    let
      pkgs = nixpkgs.legacyPackages.x86_64-linux;
      # The build needs the game's own assemblies, so it runs in your checkout, not in the Nix sandbox.
      script = name: text: {
        type = "app";
        program = pkgs.lib.getExe (pkgs.writeShellApplication {
          inherit name text;
          runtimeInputs = [ pkgs.dotnet-sdk_8 ];
        });
      };
    in
    {
      devShells.x86_64-linux.default = pkgs.mkShell { packages = [ pkgs.dotnet-sdk_8 ]; };

      apps.x86_64-linux = {
        default = script "build" ''dotnet build -c Release "$@"'';
        install = script "install" ''dotnet build -c Release -p:Install=true "$@"'';
        test = script "test" "dotnet run --project tests";
      };
    };
}
