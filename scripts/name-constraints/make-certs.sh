#!/usr/bin/env bash
# Makes the chains samples/NameConstraints.cs checks, with OpenSSL 3.4 or newer
# (OPENSSL=...), into the directory given: <name>.pem and <name>.key for each
# certificate, and cases.txt, one chain per line: the case's name, the root,
# any intermediate, the leaf. The keys are new each run. Run by run.sh.
set -euo pipefail
cd "$1"
O=${OPENSSL:-openssl}
DATES=(-not_before 20260101000000Z -not_after 20360101000000Z)
rm -f ./*.pem ./*.key ./*.csr cases.txt
serial=100
key() { $O genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out "$1.key"; }
sign() { # name issuer|- subject extfile-body
    local name=$1 issuer=$2 subj=$3
    printf '[ext]\n%s\n[dir_sect]\nC=US\nO=Acme\n[dir_sect2]\nC=US\nO=Acme\nCN=x\n[dir_other]\nC=US\nO=Other\n' "$4" > ext.cnf
    key "$name"
    $O req -new -key "$name.key" -subj "$subj" -utf8 -multivalue-rdn -config /dev/null -out "$name.csr" 2> /dev/null
    if [ "$issuer" = - ]; then
        $O x509 -req -in "$name.csr" -key "$name.key" -sha256 "${DATES[@]}" -set_serial $((serial++)) -extfile ext.cnf -extensions ext -out "$name.pem" 2> /dev/null
    else
        $O x509 -req -in "$name.csr" -CA "$issuer.pem" -CAkey "$issuer.key" -sha256 "${DATES[@]}" -set_serial $((serial++)) -extfile ext.cnf -extensions ext -out "$name.pem" 2> /dev/null
    fi
}
ca() { # name subject issuer|- constraints|-
    local body=$'basicConstraints=critical,CA:TRUE\nkeyUsage=critical,keyCertSign,cRLSign'
    [ "$4" != - ] && body+=$'\nnameConstraints=critical,'"$4"
    sign "$1" "$3" "$2" "$body"
}
leaf() { # name issuer subject san|-
    local body=$'basicConstraints=critical,CA:FALSE\nkeyUsage=critical,digitalSignature\nextendedKeyUsage=serverAuth'
    [ "$4" != - ] && body+=$'\nsubjectAltName='"$4"
    sign "$1" "$2" "$3" "$body"
}
c() { echo "$*" >> cases.txt; } # case: name root [intermediates...] leaf

ca rDns "/CN=Root DNS" - "permitted;DNS:example.com"
i=0; for n in www.example.com example.com badexample.com other.org WWW.EXAMPLE.COM; do i=$((i+1)); leaf lDns$i rDns "/CN=leaf" "DNS:$n"; c "dns-$n rDns lDns$i"; done
leaf lDnsTwo rDns "/CN=leaf" "DNS:www.example.com,DNS:other.org"; c "dns-two rDns lDnsTwo"
leaf lDnsIp rDns "/CN=leaf" "IP:10.0.0.1"; c "dns-ip-only rDns lDnsIp"

ca rDot "/CN=Root Dot" - "permitted;DNS:.example.com"
leaf lDot1 rDot "/CN=leaf" "DNS:example.com"; c "dot-apex rDot lDot1"
leaf lDot2 rDot "/CN=leaf" "DNS:a.example.com"; c "dot-sub rDot lDot2"

ca rExcl "/CN=Root Excl" - "excluded;DNS:bad.example.com"
leaf lExcl1 rExcl "/CN=leaf" "DNS:x.bad.example.com"; c "excl-sub rExcl lExcl1"
leaf lExcl2 rExcl "/CN=leaf" "DNS:good.example.com"; c "excl-other rExcl lExcl2"
leaf lExcl3 rExcl "/CN=leaf" "DNS:bad.example.com"; c "excl-same rExcl lExcl3"

ca rBoth "/CN=Root Both" - "permitted;DNS:example.com,excluded;DNS:bad.example.com"
leaf lBoth1 rBoth "/CN=leaf" "DNS:bad.example.com"; c "both-excl rBoth lBoth1"
leaf lBoth2 rBoth "/CN=leaf" "DNS:other.org"; c "both-notperm rBoth lBoth2"

ca rIp "/CN=Root IP" - "permitted;IP:10.0.0.0/255.0.0.0"
leaf lIp1 rIp "/CN=leaf" "IP:10.1.2.3"; c "ip-in rIp lIp1"
leaf lIp2 rIp "/CN=leaf" "IP:11.0.0.1"; c "ip-out rIp lIp2"
leaf lIp3 rIp "/CN=leaf" "IP:::1"; c "ip-v6 rIp lIp3"
leaf lIp4 rIp "/CN=leaf" "DNS:anything.org"; c "ip-dns rIp lIp4"

ca rMail "/CN=Root Mail" - "permitted;email:example.com"
leaf lMail1 rMail "/CN=leaf" "email:a@example.com"; c "mail-host rMail lMail1"
leaf lMail2 rMail "/CN=leaf" "email:a@sub.example.com"; c "mail-sub rMail lMail2"
leaf lMail3 rMail "/CN=leaf/emailAddress=x@other.org" "DNS:x.org"; c "mail-subject rMail lMail3"
leaf lMail4 rMail "/CN=leaf" "email:A@EXAMPLE.COM"; c "mail-case rMail lMail4"
ca rMailDot "/CN=Root MailDot" - "permitted;email:.example.com"
leaf lMailDot1 rMailDot "/CN=leaf" "email:a@sub.example.com"; c "maildot-sub rMailDot lMailDot1"
leaf lMailDot2 rMailDot "/CN=leaf" "email:a@example.com"; c "maildot-apex rMailDot lMailDot2"
ca rMailAt "/CN=Root MailAt" - "permitted;email:boss@example.com"
leaf lMailAt1 rMailAt "/CN=leaf" "email:boss@EXAMPLE.com"; c "mailat-domaincase rMailAt lMailAt1"
leaf lMailAt2 rMailAt "/CN=leaf" "email:Boss@example.com"; c "mailat-localcase rMailAt lMailAt2"

ca rDir "/CN=Root Dir" - "permitted;dirName:dir_sect"
leaf lDir1 rDir "/C=US/O=Acme/CN=leaf" -; c "dir-in rDir lDir1"
leaf lDir2 rDir "/C=US/O=  ACME  /CN=leaf" -; c "dir-canon rDir lDir2"
leaf lDir3 rDir "/C=US/O=Other/CN=leaf" -; c "dir-out rDir lDir3"
leaf lDir4 rDir "/" "DNS:x.org"; c "dir-empty rDir lDir4"
leaf lDir5 rDir "/C=US/O=Acme" -; c "dir-equal rDir lDir5"
ca rDir2 "/CN=Root Dir2" - "permitted;dirName:dir_sect2"
leaf lDir6 rDir2 "/C=US/O=Acme" -; c "dir-shorter rDir2 lDir6"

ca rUri "/CN=Root URI" - "permitted;URI:.example.com"
leaf lUri1 rUri "/CN=leaf" "URI:https://a.example.com/x"; c "uri-sub rUri lUri1"
leaf lUri2 rUri "/CN=leaf" "URI:https://example.com:443/"; c "uri-apex rUri lUri2"
leaf lUri3 rUri "/CN=leaf" "URI:urn:foo"; c "uri-urn rUri lUri3"
ca rUriHost "/CN=Root URIHost" - "permitted;URI:example.com"
leaf lUri4 rUriHost "/CN=leaf" "URI:http://EXAMPLE.com:80/a"; c "urihost-port rUriHost lUri4"
leaf lUri5 rUriHost "/CN=leaf" "URI:http://a.example.com/"; c "urihost-sub rUriHost lUri5"

# The common name, checked as a DNS name only when there is no DNS SAN.
leaf lCn1 rDns "/CN=www.other.org" -; c "cn-dns-out rDns lCn1"
leaf lCn2 rDns "/CN=Some Name" -; c "cn-plain rDns lCn2"
leaf lCn3 rDns "/CN=other.org" "DNS:www.example.com"; c "cn-with-san rDns lCn3"
leaf lCn4 rDns "/CN=www.example.com" -; c "cn-dns-in rDns lCn4"
leaf lCn5 rDns "/CN=localhost" -; c "cn-one-label rDns lCn5"
leaf lCn6 rDns "/CN=a-.b.org" -; c "cn-bad-hyphen rDns lCn6"
leaf lCn7 rDns "/CN=other.org" "IP:10.0.0.1"; c "cn-ip-san rDns lCn7"
leaf lCn8 rDns "/CN=x_y.other.org" -; c "cn-underscore rDns lCn8"

leaf lCn9 rDns "/CN=www.other.org." -; c "cn-trailing-dot rDns lCn9"
leaf lCn10 rDns "/CN=*.other.org" -; c "cn-wildcard rDns lCn10"
leaf lCnLongS rDns "/CN=microſoft.com" -; c "cn-long-s rDns lCnLongS"
leaf lCnTwo rDns "/CN=foo/CN=www.other.org" -; c "cn-two rDns lCnTwo"
leaf lCnMulti rDns "/CN=www.other.org+O=x" -; c "cn-multi-valued rDns lCnMulti"
leaf lDnsDot rDns "/CN=leaf" "DNS:www.other.org."; c "dns-trailing-dot rDns lDnsDot"
leaf lDnsStar rDns "/CN=leaf" "DNS:*.other.org"; c "dns-wildcard rDns lDnsStar"

# Constraints on an intermediate, and on the root above it.
ca iNc "/CN=Inter NC" rDns - ; ca iNc2 "/CN=Inter NC2" rDns "permitted;DNS:www.example.com"
leaf lI1 iNc2 "/CN=leaf" "DNS:www.example.com"; c "inter-ok rDns iNc2 lI1"
leaf lI2 iNc2 "/CN=leaf" "DNS:example.com"; c "inter-out rDns iNc2 lI2"
ca rPlain "/CN=Root Plain" - -
ca iP "/CN=Inter P" rPlain "excluded;DNS:other.org"
leaf lI3 iP "/CN=leaf" "DNS:a.other.org"; c "inter-excl rPlain iP lI3"
ca iName "/CN=inter.other.org" rDns -
leaf lI4 iName "/CN=leaf" "DNS:www.example.com"; c "inter-cn-not-checked rDns iName lI4"
ca iDir "/C=US/O=Other/CN=Inter" rDir -
leaf lI5 iDir "/C=US/O=Acme/CN=leaf" -; c "inter-dir-out rDir iDir lI5"

# Directory names in the alternative names, compared in canonical form too.
leaf lDirSan1 rDir "/C=US/O=Acme/CN=leaf" "dirName:dir_sect2"; c "dir-san-in rDir lDirSan1"
leaf lDirSan2 rDir "/C=US/O=Acme/CN=leaf" "dirName:dir_other"; c "dir-san-out rDir lDirSan2"
ca rDirEx "/CN=Root DirEx" - "excluded;dirName:dir_sect"
leaf lDirEx1 rDirEx "/CN=leaf" "dirName:dir_sect2"; c "dir-san-excluded rDirEx lDirEx1"
leaf lDirEx2 rDirEx "/C=US/O=Acme/CN=leaf" -; c "dir-subject-excluded rDirEx lDirEx2"
leaf lDirEx3 rDirEx "/C=US/O=Other/CN=leaf" "dirName:dir_other"; c "dir-excluded-other rDirEx lDirEx3"

# A multi-valued RDN: the constraint's SET is written O before C, which
# isn't DER order; both sides are sorted before they are compared.
ca rMulti "/CN=Root Multi" - "DER:3022a020301ea41c301a3118300b060355040a0c0441636d653009060355040613025553"
leaf lMulti1 rMulti "/C=US+O=Acme/CN=leaf" -; c "multi-rdn-in rMulti lMulti1"
leaf lMulti2 rMulti "/C=US+O=Other/CN=leaf" -; c "multi-rdn-out rMulti lMulti2"

# A URI's host is what OpenSSL's URL parser says it is: without user
# information, and ending at '?' or '#'.
leaf lUri6 rUri "/CN=leaf" "URI:https://evil.com?.example.com"; c "uri-query rUri lUri6"
leaf lUri7 rUri "/CN=leaf" "URI:https://evil.com#.example.com"; c "uri-fragment rUri lUri7"
leaf lUri8 rUri "/CN=leaf" "URI:https://u@a.example.com/"; c "uri-userinfo rUri lUri8"
leaf lUri9 rUri "/CN=leaf" "URI:https://a.example.com?x"; c "uri-query-in rUri lUri9"
leaf lUri12 rUri "/CN=leaf" "URI:https://a.example.com/x:1"; c "uri-colon-in-path rUri lUri12"
leaf lUri13 rUri "/CN=leaf" "URI:https://a.example.com/x@evil.com"; c "uri-at-in-path rUri lUri13"
leaf lUri10 rUri "/CN=leaf" "URI:https://[::1]/"; c "uri-ipv6 rUri lUri10"
leaf lUri11 rUri "/CN=leaf" "URI:https://a.example.com:8443/x?y#z"; c "uri-port-path rUri lUri11"

# Excluded e-mail, URI and IP subtrees.
ca rExMail "/CN=Root ExMail" - "excluded;email:.bad.org,excluded;URI:bad.org,excluded;IP:192.168.0.0/255.255.0.0"
leaf lExM1 rExMail "/CN=leaf" "email:a@x.bad.org"; c "excl-mail rExMail lExM1"
leaf lExM2 rExMail "/CN=leaf" "URI:https://bad.org/x"; c "excl-uri rExMail lExM2"
leaf lExM3 rExMail "/CN=leaf" "IP:192.168.1.1"; c "excl-ip rExMail lExM3"
leaf lExM5 rExMail "/CN=leaf" "URI:https://x@bad.org/"; c "excl-uri-userinfo rExMail lExM5"
leaf lExM6 rExMail "/CN=leaf" "URI:https://bad.org?q"; c "excl-uri-query rExMail lExM6"
leaf lExM7 rExMail "/CN=leaf" "URI:https://bad.org/x:1"; c "excl-uri-colon-in-path rExMail lExM7"
leaf lExM8 rExMail "/CN=leaf" "URI:https://bad.org?a:1"; c "excl-uri-colon-in-query rExMail lExM8"
leaf lExM4 rExMail "/CN=leaf" "email:a@good.org,URI:https://good.org/,IP:10.0.0.1"; c "excl-none rExMail lExM4"

# Subtrees with a minimum or a maximum, which nobody supports.
ca rMin "/CN=Root Min" - "DER:3014a0123010820b6578616d706c652e636f6d800101"
ca rMax "/CN=Root Max" - "DER:3014a0123010820b6578616d706c652e636f6d810105"
leaf lM1 rMin "/CN=leaf" "DNS:example.com"; c "subtree-min rMin lM1"
leaf lM2 rMax "/CN=leaf" "DNS:example.com"; c "subtree-max rMax lM2"
leaf lM3 rMin "/CN=leaf" "IP:10.0.0.1"; c "subtree-min-other-type rMin lM3"
leaf lMail5 rMail "/CN=leaf" "email:nobody"; c "mail-no-at rMail lMail5"
leaf lMail6 rDns "/CN=leaf" "email:nobody"; c "mail-no-at-dns-root rDns lMail6"

# Kinds of names OpenSSL can't constrain.
ca rOther "/CN=Root Other" - "permitted;otherName:1.2.3.4;UTF8:foo"
leaf lO1 rOther "/CN=leaf" "otherName:1.2.3.4;UTF8:foo"; c "othername rOther lO1"
leaf lO2 rOther "/CN=leaf" "DNS:x.org"; c "othername-dns rOther lO2"
ca rRid "/CN=Root RID" - "permitted;RID:1.2.3"
leaf lO3 rRid "/CN=leaf" "RID:1.2.3"; c "rid rRid lO3"
