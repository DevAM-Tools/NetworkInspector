<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Domain knowledge inbox

## SOME/IP Service Discovery

The Unicast Flag describes the sender's capability to receive unicast. The destination IP address determines whether the observed datagram was multicast. A subscription or its acknowledgment may reference a multicast event endpoint. SD control endpoints serve discovery traffic. See PRS_SOMEIPSD_00540, PRS_SOMEIPSD_00323 and PRS_SOMEIPSD_00857. [AUTOSAR SOME/IP Service Discovery Protocol](https://www.autosar.org/fileadmin/standards/R24-11/FO/AUTOSAR_FO_PRS_SOMEIPServiceDiscoveryProtocol.pdf)

A matching StopSubscribeEventgroup and SubscribeEventgroup can occur consecutively in one SD message. Classic Platform requires this order when the pair is sent together under SWS_Sd_00695. [AUTOSAR Classic Service Discovery](https://www.autosar.org/fileadmin/standards/R24-11/CP/AUTOSAR_CP_SWS_ServiceDiscovery.pdf#page=85)
