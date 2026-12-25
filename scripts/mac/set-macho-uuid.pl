#!/usr/bin/perl
# Usage: set-macho-uuid.pl <executable> <seed>
# Replaces the LC_UUID of a 64-bit Mach-O executable (thin, or every slice of a universal one) with a UUID
# derived from <seed>. The same seed always gives the same UUID.
#
# Why: every .NET app on macOS starts from the SDK's apphost template, so they all share one Mach-O UUID.
# macOS Local Network privacy identifies apps by that UUID (Apple TN3179), so without this WorkOps is taken for
# some other .NET app: it is never asked about or listed, and every LAN connection fails with "No route to host".
# A fixed seed also keeps the user's Local Network choice across rebuilds. Run it before codesign.
use strict;
use warnings;
use Digest::MD5 qw(md5);

my ($path, $seed) = @ARGV;
die "Usage: $0 <executable> <seed>\n" unless defined $seed && -f $path;

my $uuid = md5($seed);
# Shape it as an RFC 4122 name-based (version 3) UUID.
substr($uuid, 6, 1) = chr((ord(substr($uuid, 6, 1)) & 0x0f) | 0x30);
substr($uuid, 8, 1) = chr((ord(substr($uuid, 8, 1)) & 0x3f) | 0x80);

open(my $fh, '+<:raw', $path) or die "Cannot open $path: $!\n";
local $/;
my $data = <$fh>;

sub slice_uuid {
    my ($base) = @_;
    my $magic = unpack('V', substr($data, $base, 4));
    die sprintf("Not a 64-bit Mach-O at offset %d (magic 0x%08x)\n", $base, $magic) unless $magic == 0xfeedfacf;
    my $ncmds = unpack('V', substr($data, $base + 16, 4));
    my $at = $base + 32;
    for (1 .. $ncmds) {
        my ($cmd, $size) = unpack('VV', substr($data, $at, 8));
        die "Corrupt load command at $at\n" if $size < 8;
        if ($cmd == 0x1b) { substr($data, $at + 8, 16) = $uuid; return 1; }
        $at += $size;
    }
    die "No LC_UUID in the slice at offset $base\n";
}

my $changed = 0;
if (unpack('N', substr($data, 0, 4)) == 0xcafebabe) {
    my $count = unpack('N', substr($data, 4, 4));
    for my $i (0 .. $count - 1) { $changed += slice_uuid(unpack('N', substr($data, 8 + $i * 20 + 8, 4))); }
} else {
    $changed = slice_uuid(0);
}

seek($fh, 0, 0) or die "seek: $!\n";
print $fh $data or die "write: $!\n";
close($fh) or die "close: $!\n";
my $hex = uc unpack('H*', $uuid);
printf "Set the Mach-O UUID of %s to %s-%s-%s-%s-%s (%d slice(s))\n", $path,
    substr($hex, 0, 8), substr($hex, 8, 4), substr($hex, 12, 4), substr($hex, 16, 4), substr($hex, 20), $changed;
