#!/usr/bin/env bash
AARU_VERSION=6.0.0-beta.4
OS_NAME=$(uname)

mkdir -p build

RIDS="linux-arm64 linux-arm linux-x64 osx-x64 osx-arm64 win-arm64 win-x64 win-x86"

# Create standalone versions of the command line and of the TUI
for conf in Debug Release;
do
 for distro in ${RIDS};
 do
  dotnet publish Aaru/Aaru.csproj -f net10.0 -r ${distro} -c ${conf}
  dotnet publish Aaru.Tui/Aaru.Tui.csproj -f net10.0 -r ${distro} -c ${conf}
 done
done

# If we are compiling on Linux, create distro-specific packages
if [[ ${OS_NAME} == Linux ]]; then
 OS_RELEASE=`pcregrep -o1 -e "^ID=(?<distro_id>\w+)" /etc/os-release`

 # Build Arch Linux package
 if [[ ${OS_RELEASE} == arch || ${OS_RELEASE} == cachyos ]]; then
  echo "Building Arch Linux package..."
  tar --exclude-vcs --exclude="*/bin" --exclude="*/obj" --exclude="build" --exclude="pkg/pacman/*/*.tar.xz" \
   --exclude="pkg/pacman/*/src" --exclude="pkg/pacman/*/pkg"  --exclude="pkg/pacman/*/*.tar" \
   --exclude="pkg/pacman/*/*.asc" --exclude="*.user" --exclude=".idea" --exclude=".vs" --exclude=".vscode" \
   --exclude="build.iso" --exclude=".DS_Store" -cvf pkg/pacman/stable/aaru-src-${AARU_VERSION}.tar .
  mv .globalconfig .globalconfig.bak
  cd pkg/pacman/stable
  xz -v9e aaru-src-${AARU_VERSION}.tar
  gpg --armor --detach-sign aaru-src-${AARU_VERSION}.tar.xz
  cp PKGBUILD PKGBUILD.bak
  echo -e \\n >> PKGBUILD
  makepkg -g >> PKGBUILD
  # Build for all architectures: dotnet cross-compiles, so override CARCH per arch
  for pkgarch in x86_64 armv7h aarch64; do
   echo ""
   echo "========================================"
   echo "Building Arch Linux package for ${pkgarch}..."
   echo "========================================"
   MAKEPKG_CONF_ARCH=$(mktemp)
   cat /etc/makepkg.conf > "${MAKEPKG_CONF_ARCH}"
   echo "CARCH=${pkgarch}" >> "${MAKEPKG_CONF_ARCH}"
   makepkg --config "${MAKEPKG_CONF_ARCH}" 2>&1 | tee ../../../build/pacman-build-${pkgarch}.log || \
    echo "WARNING: Arch Linux package build for ${pkgarch} failed, but continuing..."
   rm -f "${MAKEPKG_CONF_ARCH}"
  done
  mv PKGBUILD.bak PKGBUILD
  mv aaru-src-${AARU_VERSION}.tar.xz aaru-src-${AARU_VERSION}.tar.xz.asc ../../../build
  cd ../../..
  mv .globalconfig.bak .globalconfig
  mv pkg/pacman/stable/*.pkg.tar.zst build/ 2>/dev/null || true
  # Remove the makepkg working directories, they hold a whole copy of the sources and their build outputs
  rm -rf pkg/pacman/stable/src pkg/pacman/stable/pkg
 fi

 # Build Debian packages for all architectures (on any distro if tools are available)
 if command -v dpkg-buildpackage &> /dev/null; then
  echo "Building Debian packages for all architectures..."

  # Create a temporary debian directory symlink for building
  if [ ! -L debian ]; then
   ln -s pkg/debian debian
  fi

  # Determine which tool to use
  if command -v debuild &> /dev/null; then
   BUILD_CMD="debuild"
   echo "Using debuild to build Debian packages"
  else
   BUILD_CMD="dpkg-buildpackage"
   echo "Using dpkg-buildpackage to build Debian packages"
  fi

  # Build for all three architectures
  for arch in amd64 arm64 armhf; do
   echo ""
   echo "========================================"
   echo "Building Debian package for ${arch}..."
   echo "========================================"

   # Build the package
   if [ "$BUILD_CMD" == "debuild" ]; then
    debuild -a ${arch} -us -uc -b 2>&1 | tee build/debian-build-${arch}.log || {
     echo "WARNING: Debian package build for ${arch} failed, but continuing..."
     pkg/debian/rules clean 2>/dev/null || true
     continue
    }
   else
    dpkg-buildpackage -a ${arch} -us -uc -b 2>&1 | tee build/debian-build-${arch}.log || {
     echo "WARNING: Debian package build for ${arch} failed, but continuing..."
     pkg/debian/rules clean 2>/dev/null || true
     continue
    }
   fi

   # Move generated packages to build directory
   if [ -f ../aaru_*_${arch}.deb ]; then
    mv ../aaru_*_${arch}.deb build/ 2>/dev/null || true
    echo "✓ Debian package for ${arch} moved to build directory"
   fi

   # Clean up build artifacts
   mv ../*.changes build/ 2>/dev/null || true
   mv ../*.buildinfo build/ 2>/dev/null || true
   rm -f ../*.dsc 2>/dev/null || true

   # Clean between builds
   if [ -f pkg/debian/rules ]; then
    pkg/debian/rules clean 2>/dev/null || true
   fi
  done

  # Remove temporary symlink
  rm -f debian 2>/dev/null || true

  echo ""
  echo "========================================"
  echo "Debian package build summary:"
  ls -lh build/aaru_*.deb 2>/dev/null || echo "No .deb files found"
  echo "========================================"
 else
  if [[ ${OS_RELEASE} == debian || ${OS_RELEASE} == ubuntu || ${OS_RELEASE} == linuxmint || ${OS_RELEASE} == pop || ${OS_RELEASE} == elementary ]]; then
   echo "dpkg-buildpackage not found, skipping Debian package build"
   echo "Install with: sudo apt-get install dpkg-dev debhelper"
  elif [[ ${OS_RELEASE} == arch || ${OS_RELEASE} == cachyos ]]; then
   echo "dpkg-buildpackage not found, skipping Debian package build"
   echo "Install with: sudo pacman -S dpkg debhelper fakeroot"
  fi
 fi

 # Build RPM packages for all architectures (on any distro if tools are available)
 if command -v rpmbuild &> /dev/null; then
  echo ""
  echo "Building RPM packages for all architectures..."

  # Set up RPM build environment
  RPMBUILD_DIR="${HOME}/rpmbuild"
  mkdir -p "${RPMBUILD_DIR}"/{BUILD,RPMS,SOURCES,SPECS,SRPMS}

  # Create source tarball
  echo "Creating source tarball for RPM..."
  # RPM uses tilde for pre-release versions, transform dash to tilde
  RPM_VERSION="${AARU_VERSION/-/\~}"
  tar --exclude-vcs --exclude="*/bin" --exclude="*/obj" --exclude="build" \
      --exclude="pkg/pacman/*/*.tar*" --exclude="pkg/pacman/*/src" --exclude="pkg/pacman/*/pkg" \
      --exclude="pkg/pacman/*/*.asc" --exclude="*.user" --exclude=".idea" --exclude=".vs" \
      --exclude=".vscode" --exclude="build.iso" --exclude=".DS_Store" --exclude="nupkgs" \
      --exclude="BenchmarkDotNet.Artifacts" --exclude=".fleet" \
      -czf "${RPMBUILD_DIR}/SOURCES/aaru-${RPM_VERSION}.tar.gz" \
      --transform="s,^,aaru-${RPM_VERSION}/," .

  # Verify the tarball was created with the correct name
  if [ ! -f "${RPMBUILD_DIR}/SOURCES/aaru-${RPM_VERSION}.tar.gz" ]; then
   echo "ERROR: Source tarball was not created with expected name"
   echo "Expected: ${RPMBUILD_DIR}/SOURCES/aaru-${RPM_VERSION}.tar.gz"
   echo "Found in SOURCES/:"
   ls -la "${RPMBUILD_DIR}/SOURCES/" || true
   exit 1
  fi
  echo "✓ Source tarball created: aaru-${RPM_VERSION}.tar.gz"

  # Copy spec file
  cp pkg/rpm/aaru.spec "${RPMBUILD_DIR}/SPECS/"

  # Build for all three architectures
  for arch in x86_64 aarch64 armv7hl; do
   echo ""
   echo "========================================"
   echo "Building RPM package for ${arch}..."
   echo "========================================"

   # Build the RPM
   rpmbuild -bb --target ${arch} "${RPMBUILD_DIR}/SPECS/aaru.spec" 2>&1 | tee build/rpm-build-${arch}.log || {
    echo "WARNING: RPM package build for ${arch} failed, but continuing..."
    continue
   }

   # Move generated packages to build directory, only those of the version being built,
   # as RPMS may still hold packages from previous versions
   rpm_files=("${RPMBUILD_DIR}/RPMS/${arch}/aaru-${RPM_VERSION}-"*".${arch}.rpm")
   if [ -f "${rpm_files[0]}" ]; then
    cp "${rpm_files[@]}" build/ 2>/dev/null || true
    echo "✓ RPM package for ${arch} moved to build directory"
   fi
  done

  echo ""
  echo "========================================"
  echo "RPM package build summary:"
  ls -lh build/aaru-*.rpm 2>/dev/null || echo "No .rpm files found"
  echo "========================================"
 else
  if [[ ${OS_RELEASE} == fedora || ${OS_RELEASE} == rhel || ${OS_RELEASE} == rocky || ${OS_RELEASE} == almalinux || ${OS_RELEASE} == centos ]]; then
   echo "rpmbuild not found, skipping RPM package build"
   echo "Install with: sudo dnf install rpm-build rpmdevtools"
  elif [[ ${OS_RELEASE} == opensuse* || ${OS_RELEASE} == sles ]]; then
   echo "rpmbuild not found, skipping RPM package build"
   echo "Install with: sudo zypper install rpm-build"
  elif [[ ${OS_RELEASE} == arch || ${OS_RELEASE} == cachyos ]]; then
   echo "rpmbuild not found, skipping RPM package build"
   echo "Install with: sudo pacman -S rpm-tools"
  fi
 fi
fi

# Remove stray files from published folders
rm -Rf Aaru/bin/*/net10.0/*/publish/BuildHost-net* Aaru.Tui/bin/*/net10.0/*/publish/BuildHost-net*
rm -f Aaru/bin/*/net10.0/*/publish/*.xml Aaru/bin/*/net10.0/*/publish/*.pdb
rm -f Aaru.Tui/bin/*/net10.0/*/publish/*.xml Aaru.Tui/bin/*/net10.0/*/publish/*.pdb

# Package a published project in a tarball (Linux) or a zip (macOS and Windows) per runtime and configuration
# $1: project folder, $2: published executable name, $3: name to give the executable, $4: package name prefix
package_published() {
 local project=$1 exe=$2 target=$3 prefix=$4
 local build_dir
 build_dir="$(pwd)/build"

 for conf in Debug Release;
 do
  local suffix=""
  if [[ ${conf} == Debug ]]; then
   suffix="-dbg"
  fi

  for distro in ${RIDS};
  do
   local platform format ext=""
   case ${distro} in
    linux-arm) platform=linux_armhf; format=tar ;;
    linux-arm64) platform=linux_arm64; format=tar ;;
    linux-x64) platform=linux_amd64; format=tar ;;
    osx-arm64) platform=macos_aarch64; format=zip ;;
    osx-x64) platform=macos; format=zip ;;
    win-arm64) platform=windows_aarch64; format=zip; ext=.exe ;;
    win-x64) platform=windows_x64; format=zip; ext=.exe ;;
    win-x86) platform=windows_x86; format=zip; ext=.exe ;;
   esac

   local publish="${project}/bin/${conf}/net10.0/${distro}/publish"
   local package="${prefix}-${AARU_VERSION}_${platform}${suffix}"
   local staging="${build_dir}/staging/${package}"

   if [ ! -f "${publish}/${exe}${ext}" ]; then
    echo "WARNING: ${publish}/${exe}${ext} not found, skipping ${package}"
    continue
   fi

   # Copy to a staging folder so the executable can be renamed without touching the published folder
   rm -Rf "${staging}"
   mkdir -p "${staging}"
   cp -r "${publish}"/. "${staging}"
   if [[ ${exe} != "${target}" ]]; then
    mv "${staging}/${exe}${ext}" "${staging}/${target}${ext}"
   fi

   # Ship the documentation and licenses with every package, whether the project copies them or not
   for doc in README.md Changelog.md CONTRIBUTING.md LICENSE LICENSE.MIT LICENSE.LGPL;
   do
    if [ ! -f "${staging}/${doc}" ]; then
     cp "${doc}" "${staging}/"
    fi
   done

   rm -f "${build_dir}/${package}.${format}" "${build_dir}/${package}.tar.xz"
   if [[ ${format} == tar ]]; then
    (cd "${staging}" && tar cvf "${build_dir}/${package}.tar" -- *)
   else
    (cd "${staging}" && 7z a "${build_dir}/${package}.zip" -- *)
   fi
  done
 done

 rm -Rf "${build_dir}/staging"
}

# Package tarballs and zips
package_published Aaru aaru aaru aaru
package_published Aaru.Tui Aaru.Tui aaru-tui aaru-tui

cd build
xz -9e -- *.tar
for i in *.deb *.rpm *.zip *.tar.xz *.pkg.tar.zst;
do
 gpg --armor --detach-sign "$i"
done

cd ..
rm -Rf build/macos/Aaru.app
mkdir -p build/macos/Aaru.app/Contents/Resources
mkdir -p build/macos/Aaru.app/Contents/MacOS
cp Aaru/Aaru.icns build/macos/Aaru.app/Contents/Resources
cp Aaru/Info.plist build/macos/Aaru.app/Contents
cp -r Aaru/bin/Release/net10.0/osx-x64/publish/* build/macos/Aaru.app/Contents/MacOS
rm -Rf build/macos-dbg/Aaru.app
mkdir -p build/macos-dbg/Aaru.app/Contents/Resources
mkdir -p build/macos-dbg/Aaru.app/Contents/MacOS
cp Aaru/Aaru.icns build/macos-dbg/Aaru.app/Contents/Resources
cp Aaru/Info.plist build/macos-dbg/Aaru.app/Contents
cp -r Aaru/bin/Debug/net10.0/osx-x64/publish/* build/macos-dbg/Aaru.app/Contents/MacOS
